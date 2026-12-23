import { dotnet } from './_framework/dotnet.js';

const { getAssemblyExports, getConfig, runMain } = await dotnet.create();
await runMain();
const { Tone } = await getAssemblyExports(getConfig().mainAssemblyName);

const start = document.querySelector('#start');
const stop = document.querySelector('#stop');
start.addEventListener('click', () => Tone.Start());
stop.addEventListener('click', () => Tone.Stop());
setInterval(() => {
  document.querySelector('#underruns').value = Tone.GetUnderruns();
}, 250);
start.disabled = stop.disabled = false;
