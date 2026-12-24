import { dotnet } from "./_framework/dotnet.js";

const startButton = document.getElementById("start-button");
const stopButton = document.getElementById("stop-button");
const statusElement = document.getElementById("status");
const errorOutput = document.getElementById("error-output");

let browserEntryPoint = null;
let runtimePromise = null;

let animationFrameId = 0;
let running = false;
let starting = false;
let previousTimestamp = null;
const networkStatusElement =
    document.getElementById("network-status");
function setStatus(value) {
    statusElement.textContent = value;
}

function showError(error) {
    console.error(error);

    errorOutput.hidden = false;
    errorOutput.textContent =
        error?.stack ?? String(error);

    setStatus("Error");
}

function clearError() {
    errorOutput.hidden = true;
    errorOutput.textContent = "";
}

async function getBrowserEntryPoint() {
    if (!runtimePromise) {
        runtimePromise = (async () => {
            const runtime = await dotnet.create();

            const config = runtime.getConfig();

            const assemblyExports =
                await runtime.getAssemblyExports(
                    config.mainAssemblyName);

            return assemblyExports.Game
                .Browser.Integration.BrowserEntryPoint;
        })();
    }

    return runtimePromise;
}

function stopAnimationLoop() {
    running = false;
    previousTimestamp = null;

    if (animationFrameId !== 0) {
        cancelAnimationFrame(animationFrameId);
        animationFrameId = 0;
    }
}

function stopGame() {
    if (starting) {
        return;
    }

    stopAnimationLoop();

    try {
        browserEntryPoint?.Stop();
    }
    catch (error) {
        showError(error);
    }

    startButton.disabled = false;
    stopButton.disabled = true;

    if (errorOutput.hidden) {
        setStatus("Stopped");
    }
}

function frame(timestamp) {
    animationFrameId = 0;

    if (!running) {
        return;
    }

    const deltaSeconds = previousTimestamp === null
        ? 0
        : (timestamp - previousTimestamp) / 1000;

    previousTimestamp = timestamp;

    try {
        const keepRunning =
            browserEntryPoint.Frame(deltaSeconds);
        networkStatusElement.textContent =
            browserEntryPoint.GetNetworkStatus();
        if (!keepRunning) {
            stopGame();
            return;
        }
    }
    catch (error) {
        stopAnimationLoop();

        try {
            browserEntryPoint?.Stop();
        }
        catch {
            // Сохраняем исходную ошибку кадра.
        }

        startButton.disabled = false;
        stopButton.disabled = true;

        showError(error);
        return;
    }

    animationFrameId = requestAnimationFrame(frame);
}

async function startGame() {
    if (starting || running) {
        return;
    }

    starting = true;

    startButton.disabled = true;
    stopButton.disabled = true;

    clearError();
    setStatus("Starting...");

    try {
        browserEntryPoint ??=
            await getBrowserEntryPoint();

        const baseUri =
            new URL("./", import.meta.url).href;

        await browserEntryPoint.StartAsync(baseUri);

        previousTimestamp = null;
        running = true;

        setStatus("Running");

        animationFrameId =
            requestAnimationFrame(frame);
    }
    catch (error) {
        stopAnimationLoop();

        showError(error);
    }
    finally {
        starting = false;

        startButton.disabled = running;
        stopButton.disabled = !running;
    }
}

startButton.addEventListener("click", startGame);
stopButton.addEventListener("click", stopGame);

window.addEventListener("pagehide", stopGame);