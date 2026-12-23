const query = new URLSearchParams(location.search);

// The scripts run with this page's rights, so a link must not be able to load them from another site.
function getScriptBaseUrl() {
  const scripts = query.get('scripts');
  if (scripts !== null && new URL(scripts, location.href).origin !== location.origin) {
    throw new Error('The "scripts" folder has to be on this site.');
  }
  return scripts;
}

const options = {
  latencyMs: Number(query.get('latency') ?? 100),
  scriptBaseUrl: getScriptBaseUrl(),
};
const framesPerBuffer = Number(query.get('frames') ?? 1024);

// Keep the other settings when switching between the page and a worker.
const pageQuery = new URLSearchParams(query);
pageQuery.delete('worker');
const workerQuery = new URLSearchParams(query);
workerQuery.set('worker', '');
document.getElementById('on-page').href = `?${pageQuery}`;
document.getElementById('in-worker').href = `?${workerQuery}`;

// Same methods as Tone in Program.cs, but asynchronous.
async function createWorkerTone() {
  const worker = new Worker('./worker.js', { type: 'module' });

  // Spice86.Audio asks the page for audio output, because workers have none.
  worker.addEventListener('message', async ({ data }) => {
    if (data?.spice86Audio) {
      (await import(data.spice86Audio)).serve(data.port);
    }
  });

  const calls = new Map();
  worker.addEventListener('message', ({ data: { id, result, error } }) => {
    if (calls.has(id)) {
      const { resolve, reject } = calls.get(id);
      calls.delete(id);
      error === undefined ? resolve(result) : reject(new Error(error));
    }
  });
  let nextId = 0;
  const call = (method, ...args) => new Promise((resolve, reject) => {
    const id = nextId++;
    calls.set(id, { resolve, reject });
    worker.postMessage({ id, method, args });
  });

  await call('create', options);
  return Object.fromEntries(['Start', 'Stop', 'SetMuted', 'GetUnderruns']
    .map((method) => [method, (...args) => call(method, ...args)]));
}

const tone = query.has('worker')
  ? await createWorkerTone()
  : await (await import('./tone.js')).createTone(options);

const [start, stop, mute, underruns] = ['start', 'stop', 'mute', 'underruns']
  .map((id) => document.getElementById(id));
start.addEventListener('click', () => tone.Start(framesPerBuffer));
stop.addEventListener('click', () => tone.Stop());
mute.addEventListener('change', () => tone.SetMuted(mute.checked));
setInterval(async () => {
  underruns.value = await tone.GetUnderruns();
}, 250);
start.disabled = stop.disabled = false;
