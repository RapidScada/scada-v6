// Set in *.cshtml
var ackAllowed = false;
var closeModal = false;

const CLOSE_TIMEOUT = 1000;

$(() => {
    // hide OK button
    const modalManager = ModalManager.getInstance();

    if (!ackAllowed) {
        modalManager.setButtonVisible(window, ModalButton.OK, false);
    }

    // close modal
    if (closeModal) {
        setTimeout(
            () => { modalManager.closeModal(window, true); },
            CLOSE_TIMEOUT);
    }
});
