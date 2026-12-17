class EventAckFeature extends EventAckFeatureBase {
    constructor(appEnv) {
        super(appEnv);
    }

    _showModal(action, searchParams, opt_callback) {
        ModalManager.getInstance().showModal(
            `${this.appEnv.basePath}${action}?${searchParams}`,
            new ModalOptions({ buttons: [ModalButton.OK, ModalButton.CLOSE], size: ModalSize.LARGE }),
            opt_callback);
    }

    show(eventIds, args, opt_callback) {
        const searchParams = new URLSearchParams(args ?? undefined);

        if (Array.isArray(eventIds)) {
            // cache event list which can be too long to pass in URL
            const mainApi = new MainApi({ rootPath: this.appEnv.rootPath });
            mainApi.cacheEventIds(eventIds, (dto) => {
                if (dto.ok) {
                    searchParams.set("eventListId", dto.data);
                } else {
                    console.error(dto.msg);
                    searchParams.set("eventListId", 0);
                }

                this._showModal("/Main/EventAckBulk", searchParams, opt_callback);
            });
        } else {
            searchParams.set("eventId", eventIds);
            this._showModal("/Main/EventAck", searchParams, opt_callback);
        }
    }
}
