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
        const mergedFilter = Object.assign(new EventReportFilter(), filter);
        const searchParams = new URLSearchParams();
        searchParams.append("startTime", mergedFilter.startTime);
        searchParams.append("endTime", mergedFilter.endTime);

        if (mergedFilter.archive) {
            searchParams.append("archive", mergedFilter.archive);
        }

        if (Number.isFinite(mergedFilter.objNum) && mergedFilter.objNum > 0) {
            searchParams.append("objNum", mergedFilter.objNum);
        }

        if (Number.isFinite(mergedFilter.cnlStat) && mergedFilter.cnlStat >= 0) {
            searchParams.append("cnlStat", mergedFilter.cnlStat);
        }

        if (Number.isFinite(mergedFilter.minSeverity) && mergedFilter.minSeverity > 0) {
            searchParams.append("minSeverity", mergedFilter.minSeverity);
        }

        if (Number.isFinite(mergedFilter.maxSeverity) && mergedFilter.maxSeverity > 0) {
            searchParams.append("maxSeverity", mergedFilter.maxSeverity);
        }

        if (mergedFilter.ack) {
            searchParams.append("ack", mergedFilter.ack);
        }

        return "Print/PrintEventReport?" + searchParams.toString();
    }
}
