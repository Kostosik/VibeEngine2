import { dotnet } from "./_framework/dotnet.js";

const result = document.getElementById("result");

try {
    const runtime = await dotnet.create();
    const exports = await runtime.getAssemblyExports(runtime.getConfig().mainAssemblyName);
    const run = exports.Game.Browser.Integration.BrowserContentSmoke.RunAsync;
    const baseUri = new URL("./", import.meta.url).href;
    const first = await run(baseUri);
    const second = await run(baseUri);

    result.textContent = first + "\n" + second;
    result.dataset.status = "pass";
} catch (error) {
    result.textContent = error?.stack ?? String(error);
    result.dataset.status = "fail";
    console.error(error);
}
