class ChartFeature extends ChartFeatureBase {
    constructor(appEnv) {
        super(appEnv);
    }

    getUrl(cnlNums, startDate, args) {
        return `${this.appEnv.basePath}/Chart/Chart?cnlNums=${cnlNums}&startDate=${startDate ?? ""}` +
            (args ? "&" + new URLSearchParams(args).toString() : "");
    }
}
