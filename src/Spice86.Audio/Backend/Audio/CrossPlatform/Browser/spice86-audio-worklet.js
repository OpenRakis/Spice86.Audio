// Runs on the browser's audio thread. Plays interleaved float samples from a
// ring buffer, which .NET fills through a message port.
class Spice86AudioProcessor extends AudioWorkletProcessor {
  constructor({ processorOptions: { channels, capacity, reportSamples } }) {
    super();
    this.channels = channels;
    this.ring = new Float32Array(capacity);
    this.reportSamples = reportSamples;
    this.read = 0;
    this.buffered = 0;
    this.consumed = 0;
    this.underruns = 0;
    this.playing = false;
    this.starving = true;
    this.closed = false;
    // The node's own port only delivers the port that .NET holds the other end of.
    this.port.onmessage = ({ data }) => {
      this.stream = data;
      this.stream.onmessage = (event) => this.receive(event.data);
    };
  }

  receive(message) {
    if (message instanceof Float32Array) {
      this.append(message);
    } else if (message === 'play') {
      this.playing = true;
    } else if (message === 'pause') {
      this.playing = false;
    } else if (message === 'flush') {
      this.consumed += this.buffered;
      this.buffered = 0;
      this.starving = true;
      this.report();
    } else if (message === 'close') {
      this.closed = true;
      this.stream.close();
      this.port.postMessage('closed');
    }
  }

  // .NET tracks the free space, so the samples always fit.
  append(samples) {
    const start = (this.read + this.buffered) % this.ring.length;
    const first = Math.min(samples.length, this.ring.length - start);
    this.ring.set(samples.subarray(0, first), start);
    this.ring.set(samples.subarray(first), 0);
    this.buffered += samples.length;
    this.starving = false;
  }

  report() {
    this.stream.postMessage([this.consumed, this.underruns]);
    this.consumed = 0;
  }

  process(_inputs, [output]) {
    if (this.closed) {
      return false;
    }
    if (!this.playing || this.starving) {
      return true; // Output buffers start zeroed, so this plays silence.
    }

    const wanted = output[0].length;
    const frames = Math.min(wanted, Math.floor(this.buffered / this.channels));
    let position = this.read;
    for (let frame = 0; frame < frames; frame++) {
      for (let channel = 0; channel < this.channels; channel++) {
        output[channel][frame] = this.ring[position];
        position = position + 1 === this.ring.length ? 0 : position + 1;
      }
    }
    this.read = position;
    this.buffered -= frames * this.channels;
    this.consumed += frames * this.channels;

    if (frames < wanted) {
      // Counted once per gap. Playback goes on when new samples arrive.
      this.starving = true;
      this.underruns++;
    }
    if (this.starving || this.consumed >= this.reportSamples) {
      this.report();
    }
    return true;
  }
}

registerProcessor('spice86-audio', Spice86AudioProcessor);
