class EventLogTableForm extends TableFormAsync {
    _viewHub;

    constructor(viewHub, phrases) {
        super("frmEventLog", phrases);
        this._viewHub = viewHub;
    }

    _bindEvents() {
        super._bindEvents();

        $("#btnAckSelected").on("click", () => {

        });

        $("#btnRefreshEvents").on("click", async () => {
            await this._loadTable({
                handler: "Refresh",
                resetPager: true
            });
        });

        $("#btnExportEvents").on("click", () => {

        });

        $("#divTableWrapper").on("click", ".rs-ack-item", (event) => {
            // show event acknowledgement dialog
            const eventId = $(event.currentTarget).closest("tr").attr("data-event-id");
            this._viewHub.features.eventAck.show(eventId, null, async (result) => {
                if (result) {
                    await this._loadTable({ handler: "Refresh" });
                }
            });
        });
    }

    _getDataUrl(opt_handler) {
        return opt_handler
            ? "EventLog?handler=" + opt_handler
            : "EventLog";
    }
}

// Set in *.cshtml
var tableFormPhrases = {};

$(() => {
    const viewHub = ViewHub.getInstance();
    const form = new EventLogTableForm(viewHub, tableFormPhrases);
    form.init();
});
