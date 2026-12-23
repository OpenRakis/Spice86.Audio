import { createTone } from './tone.js';

let tone;
self.addEventListener('message', async ({ data: { id, method, args } }) => {
  try {
    if (method === 'create') {
      tone = await createTone(...args);
      self.postMessage({ id });
    } else {
      self.postMessage({ id, result: tone[method](...args) });
    }
  } catch (error) {
    self.postMessage({ id, error: String(error) });
  }
});
