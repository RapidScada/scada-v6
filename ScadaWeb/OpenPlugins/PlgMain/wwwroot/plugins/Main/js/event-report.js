// Set in *.cshtml
var phrases = {};
var maxReportPeriod = 0;

function showErrorMessage(errors) {
    $("#divErrorMessage")
        .html(errors.join("<br />"))
        .prop("hidden", false);
}

function hideErrorMessage() {
    $("#divErrorMessage").prop("hidden", true);
}

function reportValidityExtra() {
    let errors = [];

    // time range
    let startTimeMs = Date.parse($("#txtStartTime").val());
    let endTimeMs = Date.parse($("#txtEndTime").val());

    if (startTimeMs > endTimeMs) {
        errors.push(phrases.invalidPeriod);
    } else if (endTimeMs - startTimeMs > maxReportPeriod * ScadaUtils.MS_PER_DAY) {
        errors.push(ScadaUtils.formatString(phrases.periodTooLong, maxReportPeriod));
    }

    if (errors.length > 0) {
        showErrorMessage(errors);
        return false;
    } else {
        return true;
    }
}

function lockGenerateButton() {
    $("#btnGenerateReport").prop("disabled", true);
    $("#divWaitHint").prop("hidden", false);

    setTimeout(() => {
        $("#btnGenerateReport").prop("disabled", false);
        $("#divWaitHint").prop("hidden", true);
    }, ScadaUtils.BUTTON_LOCK_DURATION);
}

function getReportUrl() {
    const maxSeverity = Number.parseInt($("#selMaxSeverity").val());
    return EventReportUtils.getReportUrl({
        startTime: $("#txtStartTime").val(),
        endTime: $("#txtEndTime").val(),
        archive: $("#selArchive").val(),
        objNum: Number.parseInt($("#selObj").val()),
        cnlStat: Number.parseInt($("#selStatus").val()),
        minSeverity: maxSeverity > 0 ? 1 : 0,
        maxSeverity: maxSeverity,
        ack: $("#selAck").val()
    });
}

$(() => {
    $("#btnGenerateReport").on("click", (event) => {
        event.preventDefault();
        hideErrorMessage();

        if ($("#frmReportArgs")[0].reportValidity() && reportValidityExtra()) {
            lockGenerateButton();
            window.location = getReportUrl();
        }
    });
});
