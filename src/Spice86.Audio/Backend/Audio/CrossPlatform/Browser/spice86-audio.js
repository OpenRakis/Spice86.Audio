// Page-side half of the browser backend. Imported by BrowserAudioInterop.cs.
export async function createContext(sampleRate, workletSource) {
  const context = new AudioContext({ sampleRate });
  const url = URL.createObjectURL(new Blob([workletSource], { type: 'text/javascript' }));
  try {
    await context.audioWorklet.addModule(url);
  } finally {
    URL.revokeObjectURL(url);
  }
  return context;
}

export function getSampleRate(context) {
  return context.sampleRate;
}

export function resume(context) {
  return context.resume();
}

export function createStream(context, channels, ringFrames, reportFrames, onReport) {
  const node = new AudioWorkletNode(context, 'spice86-audio', {
    numberOfInputs: 0,
    outputChannelCount: [channels],
    processorOptions: { channels, ringFrames, reportFrames },
  });
  node.port.onmessage = ({ data }) => onReport(data[0], data[1]);
  node.connect(context.destination);
  return node;
}

export function send(node, view) {
  // slice() copies out of WebAssembly memory, so the buffer can be transferred.
  const bytes = view.slice();
  node.port.postMessage(new Float32Array(bytes.buffer), [bytes.buffer]);
}

export function closeStream(node) {
  node.port.onmessage = null;
  node.port.postMessage('close');
  node.disconnect();
}
