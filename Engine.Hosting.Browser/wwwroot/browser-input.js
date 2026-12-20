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
    const listeners = new AbortController();
    const signal = listeners.signal;

    let disposed = false;
    let composing = false;
    let pendingText = "";
    let compositionTimer = null;
    let previousTextMask = 0;

    // Bit order is shared with BrowserInputBackend.GetTextKeyBit.
    const textKeys = [
        "F1", "ENTER", "BACKSPACE", "DELETE", "UP", "DOWN",
        "LEFT", "RIGHT", "HOME", "END", "ESCAPE"
    ];
    const textKeySet = new Set(textKeys);
    textKeySet.add("NUMPADENTER");

    const previousTabIndex = canvas.getAttribute("tabindex");
    const textInput = document.createElement("textarea");

    textInput.tabIndex = canvas.tabIndex < 0 ? 0 : canvas.tabIndex;
    textInput.autocomplete = "off";
    textInput.autocapitalize = "off";
    textInput.spellcheck = false;
    textInput.setAttribute("aria-label", "Game keyboard input");

    Object.assign(textInput.style, {
        position: "fixed",
        left: "0",
        top: "0",
        width: "1px",
        height: "1px",
        padding: "0",
        border: "0",
        opacity: "0",
        pointerEvents: "none"
    });

    function hasFocus() {
        return !disposed &&
            document.hasFocus() &&
            document.visibilityState !== "hidden" &&
            document.activeElement === textInput;
    }

    function cancelCompositionTimer() {
        if (compositionTimer !== null) {
            clearTimeout(compositionTimer);
            compositionTimer = null;
        }
    }

    function clearInput() {
        cancelCompositionTimer();
        pressedKeys.clear();
        pendingText = "";
        previousTextMask = 0;
        composing = false;
        textInput.value = "";
    }

    function focusTextInput() {
        if (!disposed) {
            textInput.focus({ preventScroll: true });
        }
    }

    function onKeyDown(event) {
        if (!hasFocus() || composing || event.isComposing) {
            return;
        }

        const keyName = getBindingName(event.code);

        if (!keyName) {
            return;
        }

        pressedKeys.add(keyName);

        // Normal text (including Space and paste) arrives via input.
        // Engine.UI handles special keys separately.
        if (textKeySet.has(keyName)) {
            event.preventDefault();
        }
    }

    function onKeyUp(event) {
        pressedKeys.delete(getBindingName(event.code));
    }

    function flushText() {
        cancelCompositionTimer();

        if (!hasFocus() || composing) {
            return;
        }

        pendingText += textInput.value;
        textInput.value = "";
    }

    function onInput(event) {
        if (!hasFocus() || composing || event.isComposing) {
            return;
        }

        flushText();
    }

    function onCompositionStart() {
        if (!hasFocus()) {
            return;
        }

        flushText();
        composing = true;
        pressedKeys.clear();
        previousTextMask = 0;
    }

    function onCompositionEnd() {
        if (!hasFocus() || !composing) {
            return;
        }

        composing = false;
        // Some browsers deliver the final input before compositionend.
        // Prefer the final input event; otherwise drain the committed value.
        cancelCompositionTimer();
        compositionTimer = setTimeout(flushText, 0);
    }

    function onVisibilityChanged() {
        if (document.visibilityState === "hidden") {
            clearInput();
        }
    }

    function onPointerDown(event) {
        if (event.pointerType !== "mouse") {
            return;
        }

        // Prevent the canvas's default focus action from stealing focus
        // from our text receiver. Pointer events still reach the backend.
        event.preventDefault();
        focusTextInput();
    }

    function dispose() {
        if (disposed) {
            return;
        }

        disposed = true;
        listeners.abort();
        clearInput();
        textInput.remove();

        if (previousTabIndex === null) {
            canvas.removeAttribute("tabindex");
        } else {
            canvas.setAttribute("tabindex", previousTabIndex);
        }
    }

    try {
        // The receiver replaces the canvas's tab stop, avoiding a Tab loop.
        canvas.tabIndex = -1;
        canvas.insertAdjacentElement("afterend", textInput);

        canvas.addEventListener("focus", focusTextInput, { signal });
        canvas.addEventListener("pointerdown", onPointerDown, { signal });
        textInput.addEventListener("keydown", onKeyDown, { signal });
        textInput.addEventListener("keyup", onKeyUp, { signal });
        textInput.addEventListener("input", onInput, { signal });
        textInput.addEventListener("compositionstart", onCompositionStart, { signal });
        textInput.addEventListener("compositionend", onCompositionEnd, { signal });
        textInput.addEventListener("blur", clearInput, { signal });
        window.addEventListener("blur", clearInput, { signal });
        document.addEventListener("visibilitychange", onVisibilityChanged, { signal });

        focusTextInput();

        return {
            isKeyDown(keyName) {
                return hasFocus() &&
                    pressedKeys.has(normalizeBindingName(keyName));
            },

            takeCharacters() {
                const characters = hasFocus() ? pendingText : "";
                pendingText = "";
                return characters;
            },

            takeTextKeyState() {
                let currentMask = 0;

                if (hasFocus()) {
                    for (let i = 0; i < textKeys.length; i++) {
                        const key = textKeys[i];

                        if (pressedKeys.has(key) ||
                            (key === "ENTER" && pressedKeys.has("NUMPADENTER"))) {
                            currentMask |= 1 << i;
                        }
                    }
                }

                const pressedMask = currentMask & ~previousTextMask;
                previousTextMask = currentMask;

                return currentMask | (pressedMask << textKeys.length);
            },

            dispose
        };
    } catch (error) {
        dispose();
        throw error;
    }
}

export function isKeyDown(keyboard, keyName) {
    return keyboard.isKeyDown(keyName);
}

export function takeCharacters(keyboard) {
    return keyboard.takeCharacters();
}

export function takeTextKeyState(keyboard) {
    return keyboard.takeTextKeyState();
}

export function disposeKeyboard(keyboard) {
    keyboard.dispose();
}

export function createPointer(canvasElementId) {
    const canvas = document.getElementById(canvasElementId);

    if (!(canvas instanceof HTMLCanvasElement)) {
        throw new Error(
            `Canvas '${canvasElementId}' was not found.`);
    }

    const state = {
        disposed: false,

        positionX: 0,
        positionY: 0,
        hasPosition: false,

        pendingDeltaX: 0,
        pendingDeltaY: 0,

        frameDeltaX: 0,
        frameDeltaY: 0,

        pendingScroll: 0,
        frameScroll: 0,

        pressedButtons: new Set()
    };

    function updatePosition(event) {
        const rect = canvas.getBoundingClientRect();

        const scaleX = rect.width > 0
            ? canvas.clientWidth / rect.width
            : 1;

        const scaleY = rect.height > 0
            ? canvas.clientHeight / rect.height
            : 1;

        const x = (event.clientX - rect.left) * scaleX;
        const y = (event.clientY - rect.top) * scaleY;

        if (state.hasPosition) {
            state.pendingDeltaX += x - state.positionX;
            state.pendingDeltaY += y - state.positionY;
        }

        state.positionX = x;
        state.positionY = y;
        state.hasPosition = true;
    }

    function isMousePointer(event) {
        return event.pointerType === "mouse";
    }

    function onPointerMove(event) {
        if (state.disposed || !isMousePointer(event)) {
            return;
        }

        updatePosition(event);
    }

    function onPointerDown(event) {
        if (
            state.disposed ||
            !isMousePointer(event) ||
            !canvas.contains(event.target)
        ) {
            return;
        }

        updatePosition(event);
        state.pressedButtons.add(event.button);
    }

    function onPointerUp(event) {
        if (state.disposed || !isMousePointer(event)) {
            return;
        }

        updatePosition(event);
        state.pressedButtons.delete(event.button);
    }

    function onPointerCancel(event) {
        if (!isMousePointer(event)) {
            return;
        }

        state.pressedButtons.clear();
    }

    function onWheel(event) {
        if (state.disposed) {
            return;
        }

        let deltaY = event.deltaY;

        if (event.deltaMode === WheelEvent.DOM_DELTA_LINE) {
            deltaY *= 16;
        }
        else if (event.deltaMode === WheelEvent.DOM_DELTA_PAGE) {
            deltaY *= Math.max(canvas.clientHeight, 1);
        }

        // Один стандартный шаг колеса примерно равен 1.0.
        // Прокрутка вверх возвращает положительное значение.
        state.pendingScroll += -deltaY / 100;

        event.preventDefault();
    }

    function onContextMenu(event) {
        event.preventDefault();
    }

    function onWindowBlur() {
        state.pressedButtons.clear();

        state.pendingDeltaX = 0;
        state.pendingDeltaY = 0;

        state.frameDeltaX = 0;
        state.frameDeltaY = 0;

        state.pendingScroll = 0;
        state.frameScroll = 0;
    }

    state.dispose = () => {
        if (state.disposed) {
            return;
        }

        state.disposed = true;
        state.pressedButtons.clear();

        window.removeEventListener("pointermove", onPointerMove);
        window.removeEventListener("pointerup", onPointerUp);
        window.removeEventListener("pointercancel", onPointerCancel);
        window.removeEventListener("blur", onWindowBlur);

        canvas.removeEventListener("pointerdown", onPointerDown);
        canvas.removeEventListener("wheel", onWheel);
        canvas.removeEventListener("contextmenu", onContextMenu);
    };

    window.addEventListener("pointermove", onPointerMove);
    window.addEventListener("pointerup", onPointerUp);
    window.addEventListener("pointercancel", onPointerCancel);
    window.addEventListener("blur", onWindowBlur);

    canvas.addEventListener("pointerdown", onPointerDown);
    canvas.addEventListener("wheel", onWheel, { passive: false });
    canvas.addEventListener("contextmenu", onContextMenu);

    return state;
}

export function updatePointer(pointer) {
    if (!pointer || pointer.disposed) {
        throw new Error("Pointer is unavailable.");
    }

    pointer.frameDeltaX = pointer.pendingDeltaX;
    pointer.frameDeltaY = pointer.pendingDeltaY;
    pointer.frameScroll = pointer.pendingScroll;

    pointer.pendingDeltaX = 0;
    pointer.pendingDeltaY = 0;
    pointer.pendingScroll = 0;
}

export function getPointerPositionX(pointer) {
    return pointer.positionX;
}

export function getPointerPositionY(pointer) {
    return pointer.positionY;
}

export function getPointerRelativeDeltaX(pointer) {
    return pointer.frameDeltaX;
}

export function getPointerRelativeDeltaY(pointer) {
    return pointer.frameDeltaY;
}

export function getPointerScrollDelta(pointer) {
    return pointer.frameScroll;
}

export function isPointerButtonDown(pointer, button) {
    return !pointer.disposed &&
        pointer.pressedButtons.has(button);
}

export function disposePointer(pointer) {
    pointer?.dispose?.();
}