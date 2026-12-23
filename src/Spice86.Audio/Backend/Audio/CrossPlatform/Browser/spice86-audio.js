// Connects .NET to an AudioWorklet. BrowserAudioInterop.cs imports this module.
//
// An AudioContext only exists on the page. When .NET runs in a worker, the worker sends the page
// this module's URL and a port, and the page answers with:
//
//   worker.addEventListener('message', async ({ data }) => {
//     if (data?.spice86Audio) {
//       (await import(data.spice86Audio)).serve(data.port);
//     }
//   });
//
// Samples then go straight from the worker to the audio thread, so a busy page can't interrupt them.
// The exception is WebKit, where a busy page still causes gaps.

const PageTimeoutMs = 10_000;

class PageHost {
  static async create(sampleRate, workletUrl, workletSource) {
    const context = new AudioContext({ sampleRate });
    const url = workletUrl ?? URL.createObjectURL(new Blob([workletSource], { type: 'text/javascript' }));
    try {
      await context.audioWorklet.addModule(url);
    } catch (error) {
      void context.close();
      throw error;
    } finally {
      if (!workletUrl) {
        URL.revokeObjectURL(url);
      }
    }
    return new PageHost(context);
  }

  constructor(context) {
    this.context = context;
    this.sampleRate = context.sampleRate;
    // Browsers keep audio suspended until the user interacts with the page. The listeners stay,
    // because a phone call or another app can suspend it again later.
    for (const type of ['click', 'keydown', 'touchend']) {
      document.addEventListener(type, (event) => {
        if (event.isTrusted && context.state !== 'running') {
          context.resume().catch(() => {});
        }
      }, { capture: true, passive: true });
    }
  }

  async resume() {
    await this.context.resume();
  }

  open(processorOptions, port) {
    const node = new AudioWorkletNode(this.context, 'spice86-audio', {
      numberOfInputs: 0,
      outputChannelCount: [processorOptions.channels],
      processorOptions,
    });
    node.port.onmessage = () => node.disconnect(); // Sent once the processor has closed.
    node.port.postMessage(port, [port]);
    node.connect(this.context.destination);
  }
}

class WorkerHost {
  #port;
  #calls = new Map();
  #nextId = 0;

  static async create(...args) {
    const { port1, port2 } = new MessageChannel();
    const host = new WorkerHost(port1);
    self.postMessage({ spice86Audio: import.meta.url, port: port2 }, [port2]);
    let timer;
    const timeout = new Promise((_, reject) => {
      timer = setTimeout(() => reject(new Error(
        'The page did not answer the "spice86Audio" message from the worker. It has to pass it to serve().',
      )), PageTimeoutMs);
    });
    try {
      host.sampleRate = await Promise.race([host.#call('create', args), timeout]);
    } finally {
      clearTimeout(timer);
    }
    return host;
  }

  constructor(port) {
    this.#port = port;
    port.onmessage = ({ data: { id, result, error } }) => {
      const { resolve, reject } = this.#calls.get(id);
      this.#calls.delete(id);
      error === undefined ? resolve(result) : reject(new Error(error));
    };
  }

  #call(method, args) {
    return new Promise((resolve, reject) => {
      const id = this.#nextId++;
      this.#calls.set(id, { resolve, reject });
      this.#port.postMessage({ id, method, args });
    });
  }

  resume() {
    return this.#call('resume', []);
  }

  open(processorOptions, port) {
    this.#port.postMessage({ method: 'open', args: [processorOptions, port] }, [port]);
  }
}

// Page side of a WorkerHost.
export function serve(port) {
  let host;
  port.onmessage = async ({ data: { id, method, args } }) => {
    if (method === 'open') {
      host.open(...args);
      return;
    }
    try {
      if (method === 'create') {
        host = await PageHost.create(...args);
        port.postMessage({ id, result: host.sampleRate });
      } else {
        await host.resume();
        port.postMessage({ id });
      }
    } catch (error) {
      port.postMessage({ id, error: String(error) });
    }
  };
}

export async function createHost(sampleRate, workletUrl, workletSource) {
  if (typeof AudioContext === 'function') {
    return await PageHost.create(sampleRate, workletUrl, workletSource);
  }
  if (typeof DedicatedWorkerGlobalScope === 'function') {
    return await WorkerHost.create(sampleRate, workletUrl, workletSource);
  }
  throw new Error('This browser does not support Web Audio.');
}

export function getSampleRate(host) {
  return host.sampleRate;
}

export function resume(host) {
  return host.resume();
}

export function openStream(host, channels, capacity, reportSamples, onReport) {
  const { port1, port2 } = new MessageChannel();
  port1.onmessage = ({ data: [consumed, underruns] }) => onReport(consumed, underruns);
  host.open({ channels, capacity, reportSamples }, port2);
  return port1;
}

export function write(stream, view) {
  // slice() copies out of WebAssembly memory, so the buffer can be transferred.
  const { buffer } = view.slice();
  stream.postMessage(new Float32Array(buffer), [buffer]);
}

export function control(stream, message) {
  stream.postMessage(message);
  if (message === 'close') {
    stream.onmessage = null;
  }
}
