export const webgl = {
    createContext(canvasElementId) {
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
};