class EventReportFilter {
    startTime = "";
    endTime = "";
    archive = "";
    objNum = 0;
    cnlStat = -1;
    minSeverity = 0;
    maxSeverity = 0;
    ack = "";
}

class EventReportUtils {
    static getReportUrl(filter) {
        filter = Object.assign(new EventReportFilter(), filter);
        const searchParams = new URLSearchParams();
        searchParams.append("startTime", filter.startTime);
        searchParams.append("endTime", filter.endTime);

        if (filter.archive) {
            searchParams.append("archive", filter.archive);
        }

        if (Number.isFinite(filter.objNum) && filter.objNum > 0) {
            searchParams.append("objNum", filter.objNum);
        }

        if (Number.isFinite(filter.cnlStat) && filter.cnlStat >= 0) {
            searchParams.append("cnlStat", filter.cnlStat);
        }

        if (Number.isFinite(filter.minSeverity) && filter.minSeverity > 0) {
            searchParams.append("minSeverity", filter.minSeverity);
        }

        if (Number.isFinite(filter.maxSeverity) && filter.maxSeverity > 0) {
            searchParams.append("maxSeverity", filter.maxSeverity);
        }

        if (filter.ack) {
            searchParams.append("ack", filter.ack);
        }

        return "Print/PrintEventReport?" + searchParams.toString();
    }
}
