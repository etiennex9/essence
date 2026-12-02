// The app's native modal <dialog>s, which close by themselves on Esc and on Android's Back, plus a click on the backdrop
// for browsers without closedby="any". The warning before Go when a station closes soon (ClosingDialog.razor, attachModal)
// only opens and closes. So does the hours editor (HoursEditor.razor, attachModal without the backdrop's click, and
// closedby="closerequest"): a tap beside a form would throw away what was typed in it, so only Esc, Back and its own
// buttons close it.

// A click on the backdrop closes the dialog; returns what removes the listeners.
function closeOnBackdrop(dialog) {
    let pressedOutside = false;

    // The dialog element itself is the target of clicks on its backdrop, but also on its own edges: compare with its box.
    function isOutside(e) {
        const box = dialog.getBoundingClientRect();
        return e.clientX < box.left || e.clientX > box.right || e.clientY < box.top || e.clientY > box.bottom;
    }

    function onPointerDown(e) {
        pressedOutside = e.target === dialog && isOutside(e);
    }

    // Pressed and released outside, so selecting text and letting go past the edge doesn't close it.
    function onClick(e) {
        if (pressedOutside && e.target === dialog && isOutside(e)) {
            dialog.close();
        }

        pressedOutside = false;
    }

    dialog.addEventListener("pointerdown", onPointerDown);
    dialog.addEventListener("click", onClick);
    return () => {
        dialog.removeEventListener("pointerdown", onPointerDown);
        dialog.removeEventListener("click", onClick);
    };
}

// closeOutside: a click on the backdrop closes it (false for a form).
export function attachModal(dialog, closeOutside = true) {
    const detach = closeOutside ? closeOnBackdrop(dialog) : () => {};
    return {
        open() {
            if (!dialog.open) {
                dialog.showModal();
            }
        },
        close() {
            if (dialog.open) {
                dialog.close();
            }
        },
        dispose: detach,
    };
}
