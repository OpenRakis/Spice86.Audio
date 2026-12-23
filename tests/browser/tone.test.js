// Plays samples/BrowserTone in a real browser and measures what reaches the speakers.
// Publish the sample first: dotnet publish samples/BrowserTone -c Release
//
// BROWSER   chromium (default), firefox or webkit
// CHANNEL   use an installed browser, such as chrome or msedge
// SECONDS   how long the steady playback tests listen (default 5)
import assert from 'node:assert/strict';
import { createReadStream, existsSync } from 'node:fs';
import http from 'node:http';
import path from 'node:path';
import { after, before, test } from 'node:test';
import { fileURLToPath } from 'node:url';
import * as playwright from 'playwright';

const repo = fileURLToPath(new URL('../..', import.meta.url));
const site = path.join(repo, 'samples/BrowserTone/bin/Release/net10.0/publish/wwwroot');
const scripts = path.join(repo, 'src/Spice86.Audio/Backend/Audio/CrossPlatform/Browser');
const seconds = Number(process.env.SECONDS ?? 5);
const strictPolicy = "default-src 'self'; script-src 'self' 'wasm-unsafe-eval'; img-src data:";
const types = {
  '.html': 'text/html', '.js': 'text/javascript', '.json': 'application/json', '.wasm': 'application/wasm',
};

let server;
let browser;
let origin;

before(async () => {
  assert.ok(existsSync(path.join(site, 'index.html')), `Publish the sample first: ${site} is missing`);
  server = http.createServer((request, response) => {
    // Paths under /strict/ get a Content-Security-Policy. /audio/ holds the hosted copies of the scripts.
    const url = new URL(request.url, 'http://localhost');
    const strict = url.pathname.startsWith('/strict/');
    const name = url.pathname.replace(/^\/strict/, '').replace(/\/$/, '/index.html');
    const file = name.startsWith('/audio/') ? path.join(scripts, name.slice(7)) : path.join(site, name);
    if (!existsSync(file)) {
      response.writeHead(404).end();
      return;
    }
    response.writeHead(200, {
      'content-type': types[path.extname(file)] ?? 'application/octet-stream',
      ...(strict && { 'content-security-policy': strictPolicy }),
    });
    createReadStream(file).pipe(response);
  });
  await new Promise((resolve) => server.listen(0, resolve));
  origin = `http://localhost:${server.address().port}`;
  browser = await playwright[process.env.BROWSER ?? 'chromium'].launch({ channel: process.env.CHANNEL });
});

after(async () => {
  await browser?.close();
  server?.close();
});

// Opens the sample with an analyser on everything that is connected to the speakers.
async function open(t, url) {
  const page = await browser.newPage();
  t.after(() => page.close());
  page.errors = [];
  page.on('pageerror', (error) => page.errors.push(String(error)));
  await page.addInitScript(() => {
    globalThis.AudioContext = class extends AudioContext {
      constructor(options) {
        super(options);
        globalThis.audioContext = this;
      }
    };
    const { connect } = AudioNode.prototype;
    AudioNode.prototype.connect = function (target, ...rest) {
      if (target instanceof AudioDestinationNode) {
        globalThis.tap = new AnalyserNode(this.context, { fftSize: 8192, smoothingTimeConstant: 0 });
        globalThis.tapTime = this.context.currentTime;
        connect.call(this, globalThis.tap);
      }
      return connect.call(this, target, ...rest);
    };
  });
  await page.goto(origin + url);
  return page;
}

// Half a second after the player was connected, so that listen() hears only what came after that.
const playing = (page) => page.waitForFunction(() => globalThis.tap?.context.currentTime > globalThis.tapTime + 0.5);

async function start(page) {
  await page.click('#start:enabled', { timeout: 30_000 });
  await playing(page);
}

// Loudness and pitch of the last 170 ms.
const listen = (page) => page.evaluate(() => {
  const samples = new Float32Array(tap.fftSize);
  tap.getFloatTimeDomainData(samples);
  const spectrum = new Float32Array(tap.frequencyBinCount);
  tap.getFloatFrequencyData(spectrum);
  const peak = spectrum.indexOf(Math.max(...spectrum));
  return {
    rms: Math.sqrt(samples.reduce((sum, value) => sum + value * value, 0) / samples.length),
    hz: peak * tap.context.sampleRate / tap.fftSize,
  };
});

async function assertTone(page) {
  const { rms, hz } = await listen(page);
  assert.ok(Math.abs(rms - 0.2 / Math.SQRT2) < 0.005, `loudness ${rms}`);
  assert.ok(Math.abs(hz - 440) < 6, `pitch ${hz}`);
}

const underruns = async (page) => {
  await page.waitForTimeout(600); // The sample refreshes its counter every 250 ms.
  return Number(await page.locator('#underruns').textContent());
};

for (const [name, url] of [['page', '/?'], ['worker', '/?worker&']]) {
  test(`${name}: a click anywhere starts suspended audio`, async (t) => {
    const page = await open(t, url);
    await page.waitForSelector('#start:enabled', { timeout: 30_000 });
    // Automated browsers allow autoplay, so suspend the audio by hand.
    await page.evaluate(() => audioContext.suspend());
    assert.equal(await page.evaluate(() => audioContext.state), 'suspended');
    await page.click('p');
    await page.waitForFunction(() => audioContext.state === 'running', null, { timeout: 5000 });
  });

  test(`${name}: plays a steady tone, then stops`, async (t) => {
    const page = await open(t, url);
    await start(page);
    for (let second = 0; second < seconds; second++) {
      await page.waitForTimeout(1000);
      await assertTone(page);
    }
    assert.equal(await underruns(page), 0);

    await page.click('#stop');
    await page.waitForTimeout(500);
    assert.equal((await listen(page)).rms, 0);

    await page.click('#start');
    await page.waitForTimeout(700);
    await assertTone(page);
    assert.deepEqual(page.errors, []);
  });

  test(`${name}: mute drops the audio that is already buffered`, async (t) => {
    const page = await open(t, `${url}latency=1500`);
    await start(page);
    await assertTone(page);

    await page.click('#mute');
    await page.waitForTimeout(400);
    assert.equal((await listen(page)).rms, 0);

    await page.click('#mute');
    await page.waitForTimeout(500);
    await assertTone(page);
    assert.equal(await underruns(page), 0);
  });

  test(`${name}: plays under a strict Content-Security-Policy with hosted scripts`, async (t) => {
    const page = await open(t, `/strict${url}scripts=/audio`);
    await start(page);
    await page.waitForTimeout(500);
    await assertTone(page);
  });
}

test('page: large writes cause no gaps', async (t) => {
  const page = await open(t, '/?frames=4096');
  await start(page);
  await page.waitForTimeout(2000);
  await assertTone(page);
  assert.equal(await underruns(page), 0);
});

test('page: initialization can be retried with hosted scripts', async (t) => {
  const page = await open(t, '/strict/?');
  // The policy blocks the embedded scripts.
  await page.waitForEvent('pageerror', { timeout: 30_000 });
  await page.evaluate(async () => {
    const { getAssemblyExports, getConfig } = globalThis.getDotnetRuntime(0);
    const { Tone } = await getAssemblyExports(getConfig().mainAssemblyName);
    await Tone.Initialize(100, '/audio');
    Tone.Start(1024);
  });
  await page.click('p');
  await playing(page);
  await assertTone(page);
});

// Keeps the page's thread busy for a while, several times.
const block = (page, milliseconds) => page.evaluate(async (duration) => {
  for (let i = 0; i < 10; i++) {
    const end = performance.now() + duration;
    while (performance.now() < end);
    await new Promise((resolve) => setTimeout(resolve, 100));
  }
}, milliseconds);

test('page: short stalls of the page cause no gaps', async (t) => {
  const page = await open(t, '/?');
  await start(page);
  await block(page, 40);
  assert.equal(await underruns(page), 0);
});

test('page: recovers from a stall longer than the buffer', async (t) => {
  const page = await open(t, '/?');
  await start(page);
  await block(page, 300);
  assert.ok(await underruns(page) > 0);
  await assertTone(page);
});

// WebKit delivers messages between a worker and the audio thread through the page's thread.
const webkitGaps = process.env.BROWSER === 'webkit' && 'a busy page causes gaps in WebKit';
test('worker: long stalls of the page cause no gaps', { todo: webkitGaps }, async (t) => {
  const page = await open(t, '/?worker');
  await start(page);
  await block(page, 300);
  assert.equal(await underruns(page), 0);
  await assertTone(page);
});

test('page: a long latency is honoured', async (t) => {
  // 45000 ms * 48000 Hz does not fit in 32 bits.
  const page = await open(t, '/?latency=45000');
  await start(page);
  await block(page, 300);
  assert.equal(await underruns(page), 0);
  await assertTone(page);
});

test('sample: a frame count of 0 uses the default', async (t) => {
  const page = await open(t, '/?frames=0');
  await start(page);
  await page.waitForTimeout(500);
  await assertTone(page);
});

test('sample: mute applies to players that start later', async (t) => {
  const page = await open(t, '/?');
  await page.waitForSelector('#start:enabled', { timeout: 30_000 });
  await page.click('#mute');
  await start(page);
  await page.waitForTimeout(500);
  assert.equal((await listen(page)).rms, 0);

  await page.click('#mute');
  await page.waitForTimeout(500);
  await assertTone(page);
});

test('sample: switching between page and worker keeps the settings', async (t) => {
  const page = await open(t, '/strict/?scripts=/audio&latency=200');
  await page.waitForSelector('#start:enabled', { timeout: 30_000 });
  await page.click('#in-worker');
  await page.waitForURL(/worker/);
  assert.equal(new URL(page.url()).searchParams.get('scripts'), '/audio');
  assert.equal(new URL(page.url()).searchParams.get('latency'), '200');
  await page.waitForSelector('#start:enabled', { timeout: 30_000 });
  await page.click('#on-page');
  await page.waitForURL((url) => !url.searchParams.has('worker'));
  assert.equal(new URL(page.url()).searchParams.get('scripts'), '/audio');
});

test('sample: refuses scripts from another site', async (t) => {
  const page = await open(t, '/?scripts=https://other.example/audio');
  await page.waitForTimeout(2000);
  assert.match(page.errors.join(), /has to be on this site/);
  const requests = await page.evaluate(() => performance.getEntriesByType('resource').map(({ name }) => name));
  assert.ok(!requests.some((url) => url.includes('other.example')), requests.join());
});

test('worker: reports a stream that the page cannot open', async (t) => {
  const page = await open(t, '/?worker');
  await page.waitForSelector('#start:enabled', { timeout: 30_000 });
  await page.evaluate(() => {
    globalThis.AudioWorkletNode = class {
      constructor() {
        throw new Error('no node today');
      }
    };
  });
  const message = page.waitForEvent('console', {
    predicate: (entry) => entry.text().includes('no node today'),
    timeout: 10_000,
  });
  await page.click('#start');
  assert.match((await message).text(), /could not open the audio stream/);
});

test('worker: the page can shut the audio output down', async (t) => {
  const page = await open(t, '/?');
  await page.waitForSelector('#start:enabled', { timeout: 30_000 });
  const states = await page.evaluate(async () => {
    const { serve } = await import('/audio/spice86-audio.js');
    const settle = () => new Promise((resolve) => setTimeout(resolve, 500));
    const create = { id: 0, method: 'create', args: [48000, '/audio/spice86-audio-worklet.js', null] };

    // After startup, as for a worker that was terminated.
    const running = new MessageChannel();
    const close = serve(running.port2);
    const reply = new Promise((resolve) => {
      running.port1.onmessage = resolve;
    });
    running.port1.postMessage(create);
    await reply;
    const before = audioContext.state;
    close();
    await settle();
    const after = audioContext.state;

    // During startup, as for a worker that gave up waiting.
    const pending = new MessageChannel();
    serve(pending.port2);
    const previous = audioContext;
    pending.port1.postMessage(create);
    pending.port1.postMessage({ method: 'close' });
    await settle();
    return { before, after, isNew: audioContext !== previous, abandoned: audioContext.state };
  });
  assert.notEqual(states.before, 'closed');
  assert.deepEqual({ ...states, before: '' }, { before: '', after: 'closed', isNew: true, abandoned: 'closed' });
});
