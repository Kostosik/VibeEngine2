function normalizeBindingName(name) {
    const value = String(name).trim().toUpperCase();

    switch (value) {
        case "ARROWUP": return "UP";
        case "ARROWDOWN": return "DOWN";
        case "ARROWLEFT": return "LEFT";
        case "ARROWRIGHT": return "RIGHT";
        case "SPACEBAR": return "SPACE";
        default: return value;
    }
}

function getBindingName(code) {
    if (code.startsWith("Key")) {
        return code.substring(3).toUpperCase();
    }

    if (code.startsWith("Digit")) {
        return code.substring(5);
    }

    switch (code) {
        case "ArrowUp": return "UP";
        case "ArrowDown": return "DOWN";
        case "ArrowLeft": return "LEFT";
        case "ArrowRight": return "RIGHT";
        case "Space": return "SPACE";
        default: return code.toUpperCase();
    }
}

export function createKeyboard(canvasElementId) {
    const canvas = document.getElementById(canvasElementId);

    if (!(canvas instanceof HTMLCanvasElement)) {
        throw new Error(
            `Canvas '${canvasElementId}' was not found.`);
    }

    const pressedKeys = new Set();

    let disposed = false;

    const previousTabIndex = canvas.getAttribute("tabindex");
    const changedTabIndex = canvas.tabIndex < 0;

    if (changedTabIndex) {
        canvas.tabIndex = 0;
    }

    function clearPressedKeys() {
        pressedKeys.clear();
    }

    function focusCanvas() {
        if (!disposed) {
            canvas.focus({ preventScroll: true });
        }
    }

    function onKeyDown(event) {
        if (disposed || document.activeElement !== canvas) {
            return;
        }

        const keyName = getBindingName(event.code);

        if (!keyName) {
            return;
        }

        pressedKeys.add(keyName);

        if (
            event.code === "Space" ||
            event.code.startsWith("Arrow")
        ) {
            event.preventDefault();
        }
    }

    function onKeyUp(event) {
        if (disposed) {
            return;
        }

        const keyName = getBindingName(event.code);

        pressedKeys.delete(keyName);
    }

    canvas.addEventListener("keydown", onKeyDown);
    canvas.addEventListener("keyup", onKeyUp);
    canvas.addEventListener("blur", clearPressedKeys);
    canvas.addEventListener("pointerdown", focusCanvas);

    window.addEventListener("blur", clearPressedKeys);

    canvas.focus({ preventScroll: true });

    return {
        isKeyDown(keyName) {
            if (
                disposed ||
                document.activeElement !== canvas
            ) {
                return false;
            }

            return pressedKeys.has(
                normalizeBindingName(keyName));
        },

        dispose() {
            if (disposed) {
                return;
            }

            disposed = true;

            clearPressedKeys();

            canvas.removeEventListener("keydown", onKeyDown);
            canvas.removeEventListener("keyup", onKeyUp);
            canvas.removeEventListener("blur", clearPressedKeys);
            canvas.removeEventListener("pointerdown", focusCanvas);

            window.removeEventListener("blur", clearPressedKeys);

            if (changedTabIndex) {
                if (previousTabIndex === null) {
                    canvas.removeAttribute("tabindex");
                } else {
                    canvas.setAttribute(
                        "tabindex",
                        previousTabIndex);
                }
            }
        }
    };
}

export function isKeyDown(keyboard, keyName) {
    return keyboard.isKeyDown(keyName);
}

export function disposeKeyboard(keyboard) {
    keyboard.dispose();
}