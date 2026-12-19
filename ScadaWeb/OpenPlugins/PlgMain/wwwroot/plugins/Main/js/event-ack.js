// Set in *.cshtml
var ackAllowed = false;
var closeModal = false;

const CLOSE_TIMEOUT = 1000;

$(() => {
    // set event color
    const eventColor = $("#tblEvent").attr("data-color");

    if (eventColor) {
        $("#tblEvent td").css("color", eventColor);
    }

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
