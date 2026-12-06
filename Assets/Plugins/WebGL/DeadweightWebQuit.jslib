mergeInto(LibraryManager.library, {
    DeadweightWebQuit_TryQuit: function () {
        try {
            if (document.pointerLockElement && document.exitPointerLock) {
                document.exitPointerLock();
            }
        } catch (e) {}

        try {
            if (document.fullscreenElement && document.exitFullscreen) {
                document.exitFullscreen();
            } else if (document.webkitFullscreenElement && document.webkitExitFullscreen) {
                document.webkitExitFullscreen();
            }
        } catch (e) {}

        try {
            window.close();
        } catch (e) {}
    }
});
