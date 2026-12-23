class EventLogTableForm extends TableFormAsync {
    _viewHub;

    constructor(viewHub, phrases) {
        super("frmEventLog", phrases);
        this._viewHub = viewHub;
    }

    _bindEvents() {
        super._bindEvents();

        $("#btnAckSelected").on("click", () => {
            // show event acknowledgement dialog
            this._viewHub.features.eventAck.show(this._getSelectedEventIds(), null, async (result) => {
                if (result) {
                    await this._loadTable({ handler: "RefreshTable" });
                }
            });
        });

        $("#btnRefreshEvents").on("click", async () => {
            // refresh table
            await this._loadTable({
                handler: "RefreshTable",
                resetPager: true
            });
        });

        $("#btnExportEvents").on("click", () => {
            // generate report
            window.location = this._getReportUrl();
        });

        $("#divTableWrapper")
            .on("change", ".rs-table-select-all", (event) => {
                // select/deselect all events
                const selectAllIsChecked = $(event.currentTarget).prop("checked");
                $("#divTableWrapper input.rs-table-select-row")
                    .prop({ checked: selectAllIsChecked, indeterminate: false });
                this._disableAckButton(!selectAllIsChecked);
            })
            .on("change", ".rs-table-select-row", (event) => {
                // update the select all checkbox
                this._updateSelectAll();
            })
            .on("click", ".rs-ack-item", (event) => {
                // show event acknowledgement dialog
                const rowElem = $(event.currentTarget).closest("tr");
                const eventId = rowElem.attr("data-event-id");
                this._viewHub.features.eventAck.show(eventId, null, async (result) => {
                    if (result) {
                        await this._loadRow({
                            handler: "RefreshRow",
                            fields: { eventId },
                            rowElem: rowElem
                        });
                    }
                });
            });
    }

    async _loadTable(...args) {
        this._disableAckButton(true);
        await super._loadTable(...args);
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

        this._disableAckButton(checkedCount === 0);
    }

    _getSelectedEventIds() {
        const eventIds = [];

        $("#divTableWrapper input.rs-table-select-row:checked").each((index, element) => {
            const eventId = $(element).closest("tr").attr("data-event-id");
            eventIds.push(eventId);
        });

        return eventIds;
    }

    _disableAckButton(value) {
        $("#btnAckSelected").prop("disabled", value);
    }

    _getReportUrl() {
        const maxSeverity = Number.parseInt($("#selMaxSeverity").val());
        return EventReportUtils.getReportUrl({
            startTime: $("#txtStartTime").val(),
            endTime: $("#txtEndTime").val(),
            archive: "",
            objNum: Number.parseInt($("#selObj").val()),
            cnlStat: Number.parseInt($("#selStatus").val()),
            minSeverity: maxSeverity > 0 ? 1 : 0,
            maxSeverity: maxSeverity,
            ack: $("#selAck").val()
        });
    }
}

// Set in *.cshtml
var tableFormPhrases = {};

$(() => {
    const viewHub = ViewHub.getInstance();
    const form = new EventLogTableForm(viewHub, tableFormPhrases);
    form.init();
});
