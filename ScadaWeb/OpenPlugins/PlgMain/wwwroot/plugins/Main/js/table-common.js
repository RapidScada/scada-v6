// Set in *.cshtml
var archiveBit = -1;
var pluginOptions = {
    refreshRate: 1000,
    eventCount: 100,
    eventDepth: 2
};

const viewHub = ViewHub.getInstance();
const mainApi = new MainApi({ rootPath: viewHub.appEnv.rootPath });
let errorTimeoutID = 0;

function showErrorBadge() {
    clearTimeout(errorTimeoutID);
    $("#spanErrorBadge").prop("hidden", false);

    errorTimeoutID = setTimeout(() => {
        errorTimeoutID = 0;
        $("#spanErrorBadge").prop("hidden", true);
    }, ScadaUtils.ERROR_DISPLAY_DURATION);
}
