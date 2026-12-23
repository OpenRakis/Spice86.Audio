import { dotnet } from './_framework/dotnet.js';

// Loads .NET, on the page or in a worker, and returns the [JSExport] methods of Program.cs.
export async function createTone({ latencyMs, scriptBaseUrl }) {
  const { getAssemblyExports, getConfig, runMain } = await dotnet.create();
  await runMain();
  const { Tone } = await getAssemblyExports(getConfig().mainAssemblyName);
  await Tone.Initialize(latencyMs, scriptBaseUrl);
  return Tone;
}
