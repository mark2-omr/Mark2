// Shows the first images of the gallery at the top of the window.
function scrollToGallery() {
    document.getElementById('gallery')?.scrollIntoView();
}

// The position of a click on the image in the view, from 0 to 1 in each direction.
// The img element fills the view, so there can be empty space next to the image displayed in it
// (object-fit: contain). A click there counts as one on the closest edge of the image.
function imagePoint(view, offsetX, offsetY) {
    const image = view.querySelector('img');
    const scale = Math.min(image.clientWidth / image.naturalWidth, image.clientHeight / image.naturalHeight);
    const position = (offset, elementSize, naturalSize) => {
        const size = naturalSize * scale;
        return Math.min(Math.max((offset - (elementSize - size) / 2) / size, 0), 1);
    };
    return [
        position(offsetX, image.clientWidth, image.naturalWidth),
        position(offsetY, image.clientHeight, image.naturalHeight)
    ];
}

// Scrolls the view so that this position of the image is at its center.
function scrollToImagePoint(view, [x, y]) {
    const image = view.querySelector('img');
    view.scrollLeft = image.clientWidth * x - view.clientWidth / 2;
    view.scrollTop = image.clientHeight * y - view.clientHeight / 2;
}
