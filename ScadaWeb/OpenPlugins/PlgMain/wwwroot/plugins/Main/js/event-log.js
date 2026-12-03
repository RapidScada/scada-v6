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

        $("#divTableWrapper")
            .on("change", ".rs-table-select-all", (event) => {
                // select/deselect all events
                const selectAllIsChecked = $(event.currentTarget).prop("checked");
                $("#divTableWrapper input.rs-table-select-row")
                    .prop({ checked: selectAllIsChecked, indeterminate: false });
            })
            .on("change", ".rs-table-select-row", (event) => {
                // update the select all checkbox
                this._updateSelectAll();
            })
            .on("click", ".rs-ack-item", (event) => {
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

    _updateSelectAll() {
        const chkSelectAll = $("#chkSelectAll");
        const chkSelectRow = $("#divTableWrapper input.rs-table-select-row");
        const checkedCount = chkSelectRow.filter(':checked').length;

        if (checkedCount === 0) {
            chkSelectAll.prop({ checked: false, indeterminate: false });
        } else if (checkedCount === chkSelectRow.length) {
            chkSelectAll.prop({ checked: true, indeterminate: false });
        } else {
            chkSelectAll.prop({ checked: false, indeterminate: true });
        }
    }
}

// Set in *.cshtml
var tableFormPhrases = {};

$(() => {
    const viewHub = ViewHub.getInstance();
    const form = new EventLogTableForm(viewHub, tableFormPhrases);
    form.init();
});
