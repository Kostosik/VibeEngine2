import { dotnet } from "./_framework/dotnet.js";

const fontInput = document.getElementById("font");
const runButton = document.getElementById("run");
const result = document.getElementById("result");

let runtimePromise;

runButton.addEventListener("click", async () => {
    const file = fontInput.files[0];

    if (!file) {
        result.textContent = "Select a font first.";
        return;
    }

    runButton.disabled = true;
    result.textContent = "Running...";

    try {
        runtimePromise ??= dotnet.create();
        const runtime = await runtimePromise;
        const exports = await runtime.getAssemblyExports(
            runtime.getConfig().mainAssemblyName);
        const bytes = new Uint8Array(await file.arrayBuffer());

        result.textContent = exports.Game.Browser.Integration
            .BrowserFontRasterizationProbe.Run(bytes);
        console.log(result.textContent);
    }
    catch (error) {
        result.textContent = "FAIL: " + (error?.stack ?? String(error));
        console.error(error);
    }
    finally {
        runButton.disabled = false;
    }
});
