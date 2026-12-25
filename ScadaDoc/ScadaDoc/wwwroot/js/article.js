document.addEventListener("DOMContentLoaded", () => {
    // scroll to the active item of the table of contents
    document.querySelector("#divTocWrapper .item-text.active")
        ?.scrollIntoView({
            behavior: "smooth",
            block: "nearest",
            inline: "start"
        });
});
