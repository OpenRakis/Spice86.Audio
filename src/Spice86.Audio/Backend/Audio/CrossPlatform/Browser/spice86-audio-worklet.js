// Runs on the browser's audio thread. Holds a ring buffer of interleaved
// float samples that the page (or a worker) fills through the message port.
class Spice86AudioProcessor extends AudioWorkletProcessor {
  constructor(options) {
    super();
    const { channels, ringFrames, reportFrames } = options.processorOptions;
    this.channels = channels;
    this.ringFrames = ringFrames;
    this.reportFrames = reportFrames;
    this.ring = new Float32Array(ringFrames * channels);
    this.readFrame = 0;
    this.bufferedFrames = 0;
    this.consumedSinceReport = 0;
    this.underruns = 0;
    this.primed = false;
    this.closed = false;
    this.port.onmessage = ({ data }) => this.receive(data);
  }

  receive(data) {
    if (data === 'close') {
      this.closed = true;
      return;
    }
    const frames = Math.min(data.length / this.channels, this.ringFrames - this.bufferedFrames);
    const start = ((this.readFrame + this.bufferedFrames) % this.ringFrames) * this.channels;
    const samples = frames * this.channels;
    const first = Math.min(samples, this.ring.length - start);
    this.ring.set(data.subarray(0, first), start);
    this.ring.set(data.subarray(first, samples), 0);
    this.bufferedFrames += frames;
    this.primed = true;
  }

  process(_inputs, outputs) {
    if (this.closed) {
      return false;
    }
    const output = outputs[0];
    const wanted = output[0].length;
    const frames = Math.min(wanted, this.bufferedFrames);
    for (let i = 0; i < frames; i++) {
      const base = ((this.readFrame + i) % this.ringFrames) * this.channels;
      for (let channel = 0; channel < output.length; channel++) {
        output[channel][i] = this.ring[base + channel];
      }
    }
    // Output buffers start zeroed, so missing frames are already silent.
    this.readFrame = (this.readFrame + frames) % this.ringFrames;
    this.bufferedFrames -= frames;
    if (frames < wanted && this.primed) {
      this.underruns++;
    }

    this.consumedSinceReport += frames;
    if (this.consumedSinceReport >= this.reportFrames || (this.primed && frames < wanted)) {
      this.port.postMessage([this.consumedSinceReport, this.underruns]);
      this.consumedSinceReport = 0;
    }
    return true;
  }
}

registerProcessor('spice86-audio', Spice86AudioProcessor);
