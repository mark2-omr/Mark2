// Shows the first images of the gallery at the top of the window.
function scrollToGallery() {
    document.getElementById('gallery')?.scrollIntoView();
}

// The position of a click on the image in the view, from 0 to 1 in each direction.
function imagePoint(view, offsetX, offsetY) {
    const image = view.querySelector('img');
    return [offsetX / image.clientWidth, offsetY / image.clientHeight];
}

// Scrolls the view so that this position of the image is at its center.
function scrollToImagePoint(view, [x, y]) {
    const image = view.querySelector('img');
    view.scrollLeft = image.clientWidth * x - view.clientWidth / 2;
    view.scrollTop = image.clientHeight * y - view.clientHeight / 2;
}
