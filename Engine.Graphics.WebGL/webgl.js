export function createContext(canvasElementId) {
    const canvas = document.getElementById(canvasElementId);

    if (!(canvas instanceof HTMLCanvasElement)) {
        throw new Error(
            `Canvas '${canvasElementId}' not found.`);
    }

    const gl = canvas.getContext("webgl2");

    if (!gl) {
        throw new Error(
            "WebGL2 context creation failed.");
    }

    return { canvas, gl };
}

function getGl(context) {
    if (!context?.gl) {
        throw new Error("Invalid WebGL2 context handle.");
    }

    return context.gl;
}

export function viewport(context, x, y, width, height) {
    getGl(context).viewport(x, y, width, height);
}

export function clearColor(context, red, green, blue, alpha) {
    getGl(context).clearColor(red, green, blue, alpha);
}

export function clear(context, mask) {
    getGl(context).clear(mask);
}

export function flush(context) {
    getGl(context).flush();
}