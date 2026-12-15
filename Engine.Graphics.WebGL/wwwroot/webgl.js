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

export function getMaxAnisotropy(context) {
    const gl = getGl(context);

    const extension = gl.getExtension(
        "EXT_texture_filter_anisotropic");

    if (!extension) {
        return 1.0;
    }

    const maxAnisotropy = gl.getParameter(
        extension.MAX_TEXTURE_MAX_ANISOTROPY_EXT);

    return Number.isFinite(maxAnisotropy)
        ? maxAnisotropy
        : 1.0;
}

function getGl(context) {
    if (!context?.gl) {
        throw new Error("Invalid WebGL2 context handle.");
    }

    return context.gl;
}

function createTextureSourceData(pixels, pixelType) {
    if (!pixels) {
        throw new TypeError("Texture pixel data is missing.");
    }

    // byte[] из C# interop преобразуется в массив чисел.
    // Нормализуем данные к Uint8Array.
    const bytes = pixels instanceof Uint8Array
        ? new Uint8Array(pixels)
        : Uint8Array.from(pixels);

    switch (pixelType) {
        case 0x1401: // UNSIGNED_BYTE
            return bytes;

        case 0x140B: // HALF_FLOAT
            if (bytes.byteLength % 2 !== 0) {
                throw new RangeError(
                    "Half-float texture data must contain an even number of bytes.");
            }

            return new Uint16Array(
                bytes.buffer,
                bytes.byteOffset,
                bytes.byteLength / 2);

        case 0x1406: // FLOAT
            if (bytes.byteLength % 4 !== 0) {
                throw new RangeError(
                    "Float texture data must contain a multiple of four bytes.");
            }

            return new Float32Array(
                bytes.buffer,
                bytes.byteOffset,
                bytes.byteLength / 4);

        default:
            throw new Error(
                `Unsupported WebGL texture pixel type: ${pixelType}.`);
    }
}

export function createTexture(
    context,
    width,
    height,
    internalFormat,
    pixelFormat,
    pixelType,
    minFilter,
    magFilter,
    wrapS,
    wrapT,
    anisotropy,
    pixels,
    hasPixelData,
    generateMipmaps) {

    const gl = getGl(context);

    const texture = gl.createTexture();

    if (!texture) {
        throw new Error("WebGL failed to create a texture.");
    }

    try {
        gl.bindTexture(gl.TEXTURE_2D, texture);

        gl.texParameteri(
            gl.TEXTURE_2D,
            gl.TEXTURE_MIN_FILTER,
            minFilter);

        gl.texParameteri(
            gl.TEXTURE_2D,
            gl.TEXTURE_MAG_FILTER,
            magFilter);

        gl.texParameteri(
            gl.TEXTURE_2D,
            gl.TEXTURE_WRAP_S,
            wrapS);

        gl.texParameteri(
            gl.TEXTURE_2D,
            gl.TEXTURE_WRAP_T,
            wrapT);

        if (anisotropy > 1.0) {
            const extension = gl.getExtension(
                "EXT_texture_filter_anisotropic");

            if (!extension) {
                throw new Error(
                    "Anisotropic filtering is not supported.");
            }

            gl.texParameterf(
                gl.TEXTURE_2D,
                extension.TEXTURE_MAX_ANISOTROPY_EXT,
                anisotropy);
        }

        const sourceData = hasPixelData
            ? createTextureSourceData(pixels, pixelType)
            : null;

        gl.texImage2D(
            gl.TEXTURE_2D,
            0,
            internalFormat,
            width,
            height,
            0,
            pixelFormat,
            pixelType,
            sourceData);

        if (generateMipmaps) {
            gl.generateMipmap(gl.TEXTURE_2D);
        }

        return texture;
    }
    catch (error) {
        gl.deleteTexture(texture);
        throw error;
    }
    finally {
        gl.bindTexture(gl.TEXTURE_2D, null);
    }
}

export function deleteTexture(context, texture) {
    const gl = getGl(context);

    if (texture) {
        gl.deleteTexture(texture);
    }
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

// -----------------------------------------------------------------------------
// Context
// -----------------------------------------------------------------------------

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

export function getMaxAnisotropy(context) {
    const gl = getGl(context);

    const extension = gl.getExtension(
        "EXT_texture_filter_anisotropic");

    if (!extension) {
        return 1.0;
    }

    const maxAnisotropy = gl.getParameter(
        extension.MAX_TEXTURE_MAX_ANISOTROPY_EXT);

    return Number.isFinite(maxAnisotropy)
        ? maxAnisotropy
        : 1.0;
}

// -----------------------------------------------------------------------------
// Textures
// -----------------------------------------------------------------------------

function createTextureSourceData(pixels, pixelType) {
    if (!pixels) {
        throw new TypeError(
            "Texture pixel data is missing.");
    }

    const bytes = pixels instanceof Uint8Array
        ? new Uint8Array(pixels)
        : Uint8Array.from(pixels);

    switch (pixelType) {
        case 0x1401: // UNSIGNED_BYTE
            return bytes;

        case 0x140B: // HALF_FLOAT
            if (bytes.byteLength % 2 !== 0) {
                throw new RangeError(
                    "Half-float texture data must contain an even number of bytes.");
            }

            return new Uint16Array(
                bytes.buffer,
                bytes.byteOffset,
                bytes.byteLength / 2);

        case 0x1406: // FLOAT
            if (bytes.byteLength % 4 !== 0) {
                throw new RangeError(
                    "Float texture data must contain a multiple of four bytes.");
            }

            return new Float32Array(
                bytes.buffer,
                bytes.byteOffset,
                bytes.byteLength / 4);

        default:
            throw new Error(
                `Unsupported WebGL texture pixel type: ${pixelType}.`);
    }
}

export function createTexture(
    context,
    width,
    height,
    internalFormat,
    pixelFormat,
    pixelType,
    minFilter,
    magFilter,
    wrapS,
    wrapT,
    anisotropy,
    pixels,
    hasPixelData,
    generateMipmaps) {

    const gl = getGl(context);

    const texture = gl.createTexture();

    if (!texture) {
        throw new Error(
            "WebGL failed to create a texture.");
    }

    try {
        gl.bindTexture(
            gl.TEXTURE_2D,
            texture);

        gl.texParameteri(
            gl.TEXTURE_2D,
            gl.TEXTURE_MIN_FILTER,
            minFilter);

        gl.texParameteri(
            gl.TEXTURE_2D,
            gl.TEXTURE_MAG_FILTER,
            magFilter);

        gl.texParameteri(
            gl.TEXTURE_2D,
            gl.TEXTURE_WRAP_S,
            wrapS);

        gl.texParameteri(
            gl.TEXTURE_2D,
            gl.TEXTURE_WRAP_T,
            wrapT);

        if (anisotropy > 1.0) {
            const extension = gl.getExtension(
                "EXT_texture_filter_anisotropic");

            if (!extension) {
                throw new Error(
                    "Anisotropic filtering is not supported.");
            }

            gl.texParameterf(
                gl.TEXTURE_2D,
                extension.TEXTURE_MAX_ANISOTROPY_EXT,
                anisotropy);
        }

        const sourceData = hasPixelData
            ? createTextureSourceData(pixels, pixelType)
            : null;

        gl.texImage2D(
            gl.TEXTURE_2D,
            0,
            internalFormat,
            width,
            height,
            0,
            pixelFormat,
            pixelType,
            sourceData);

        if (generateMipmaps) {
            gl.generateMipmap(gl.TEXTURE_2D);
        }

        return texture;
    }
    catch (error) {
        gl.deleteTexture(texture);
        throw error;
    }
    finally {
        gl.bindTexture(
            gl.TEXTURE_2D,
            null);
    }
}

export function deleteTexture(context, texture) {
    const gl = getGl(context);

    if (texture) {
        gl.deleteTexture(texture);
    }
}

// -----------------------------------------------------------------------------
// Render targets
// -----------------------------------------------------------------------------

export function createRenderTarget(
    context,
    colorTexture,
    depthTexture,
    width,
    height,
    hasColorAttachment,
    hasDepthAttachment,
    depthAttachmentMode) {

    const gl = getGl(context);

    if (width <= 0 || height <= 0) {
        throw new RangeError(
            "Render target dimensions must be positive.");
    }

    if (!hasColorAttachment && !hasDepthAttachment) {
        throw new Error(
            "A render target must have at least one attachment.");
    }

    if (hasColorAttachment && !colorTexture) {
        throw new Error(
            "Color attachment texture is missing.");
    }

    const useDepthTexture =
        hasDepthAttachment && depthAttachmentMode === 1;

    const useDepthRenderbuffer =
        hasDepthAttachment && depthAttachmentMode === 0;

    if (useDepthTexture && !depthTexture) {
        throw new Error(
            "Depth attachment texture is missing.");
    }

    if (hasDepthAttachment &&
        !useDepthTexture &&
        !useDepthRenderbuffer) {
        throw new Error(
            `Unsupported depth attachment mode: ${depthAttachmentMode}.`);
    }

    const previousFramebuffer = gl.getParameter(
        gl.FRAMEBUFFER_BINDING);

    const previousRenderbuffer = gl.getParameter(
        gl.RENDERBUFFER_BINDING);

    const framebuffer = gl.createFramebuffer();

    if (!framebuffer) {
        throw new Error(
            "WebGL failed to create a framebuffer.");
    }

    let depthRenderbuffer = null;

    try {
        gl.bindFramebuffer(
            gl.FRAMEBUFFER,
            framebuffer);

        // Color attachment.
        if (hasColorAttachment) {
            gl.framebufferTexture2D(
                gl.FRAMEBUFFER,
                gl.COLOR_ATTACHMENT0,
                gl.TEXTURE_2D,
                colorTexture,
                0);

            gl.drawBuffers([
                gl.COLOR_ATTACHMENT0
            ]);

            gl.readBuffer(
                gl.COLOR_ATTACHMENT0);
        }
        else {
            // Depth-only framebuffer.
            gl.drawBuffers([
                gl.NONE
            ]);

            gl.readBuffer(
                gl.NONE);
        }

        // Depth attachment.
        if (useDepthTexture) {
            gl.framebufferTexture2D(
                gl.FRAMEBUFFER,
                gl.DEPTH_ATTACHMENT,
                gl.TEXTURE_2D,
                depthTexture,
                0);
        }
        else if (useDepthRenderbuffer) {
            depthRenderbuffer = gl.createRenderbuffer();

            if (!depthRenderbuffer) {
                throw new Error(
                    "WebGL failed to create a depth renderbuffer.");
            }

            gl.bindRenderbuffer(
                gl.RENDERBUFFER,
                depthRenderbuffer);

            gl.renderbufferStorage(
                gl.RENDERBUFFER,
                gl.DEPTH_COMPONENT24,
                width,
                height);

            gl.framebufferRenderbuffer(
                gl.FRAMEBUFFER,
                gl.DEPTH_ATTACHMENT,
                gl.RENDERBUFFER,
                depthRenderbuffer);
        }

        const status = gl.checkFramebufferStatus(
            gl.FRAMEBUFFER);

        if (status !== gl.FRAMEBUFFER_COMPLETE) {
            throw new Error(
                `WebGL framebuffer is incomplete: 0x${status.toString(16)}.`);
        }

        return {
            framebuffer,
            depthRenderbuffer
        };
    }
    catch (error) {
        if (depthRenderbuffer) {
            gl.deleteRenderbuffer(depthRenderbuffer);
        }

        gl.deleteFramebuffer(framebuffer);

        throw error;
    }
    finally {
        gl.bindRenderbuffer(
            gl.RENDERBUFFER,
            previousRenderbuffer);

        gl.bindFramebuffer(
            gl.FRAMEBUFFER,
            previousFramebuffer);
    }
}

export function deleteRenderTarget(context, target) {
    const gl = getGl(context);

    if (!target) {
        return;
    }

    if (target.framebuffer) {
        const currentFramebuffer = gl.getParameter(
            gl.FRAMEBUFFER_BINDING);

        if (currentFramebuffer === target.framebuffer) {
            gl.bindFramebuffer(
                gl.FRAMEBUFFER,
                null);
        }

        gl.deleteFramebuffer(
            target.framebuffer);

        target.framebuffer = null;
    }

    if (target.depthRenderbuffer) {
        gl.deleteRenderbuffer(
            target.depthRenderbuffer);

        target.depthRenderbuffer = null;
    }
}

export function bindRenderTarget(context, target, hasTarget) {
    const gl = getGl(context);

    const framebuffer = hasTarget
        ? target?.framebuffer
        : null;

    if (hasTarget && !framebuffer) {
        throw new Error(
            "Invalid WebGL render target.");
    }

    gl.bindFramebuffer(
        gl.FRAMEBUFFER,
        framebuffer);
}