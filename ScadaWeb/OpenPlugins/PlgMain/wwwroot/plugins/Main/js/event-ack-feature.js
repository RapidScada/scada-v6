class EventAckFeature extends EventAckFeatureBase {
    constructor(appEnv) {
        super(appEnv);
    }

    show(eventIds, args, opt_callback) {
        const params = new URLSearchParams(args ?? undefined);
        let action;

        if (Array.isArray(eventIds)) {
            action = "/Main/EventAckBulk";

            for (const id of eventIds) {
                params.append("ids", id);
            }
        } else {
            action = "/Main/EventAck";
            params.set("eventId", eventIds);
        }

        ModalManager.getInstance().showModal(
            `${appEnv.basePath}${action}?${params}`,
            new ModalOptions({ buttons: [ModalButton.OK, ModalButton.CLOSE], size: ModalSize.LARGE }),
            opt_callback);
    }
}
