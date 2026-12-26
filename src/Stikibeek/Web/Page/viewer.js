const $ = id => document.getElementById(id);
const MOST_ZOOM = 4, STEP_ZOOM = 2.5, DOUBLE_TAP = 300, TAP_MOVE = 10;

const dialog = $('viewer'), stage = $('viewer-stage'), image = $('viewer-image');
const fingers = new Map();
let shown = null; // The card being shown, or null.
let fit = 1, scale = 1, x = 0, y = 0;
let lastTap = { time: 0, x: 0, y: 0 }, moved = 0;

function place() {
  const width = image.naturalWidth * scale, height = image.naturalHeight * scale;
  const inside = (position, size, room) => size <= room ? (room - size) / 2 : Math.min(0, Math.max(room - size, position));
  x = inside(x, width, stage.clientWidth);
  y = inside(y, height, stage.clientHeight);
  image.style.transform = `translate(${x}px, ${y}px) scale(${scale})`;
}

/** Zooms while keeping the point under the finger where it is. */
function zoomAt(px, py, wanted) {
  const next = Math.min(Math.max(wanted, fit), Math.max(MOST_ZOOM, fit));
  x = px - (px - x) * next / scale;
  y = py - (py - y) * next / scale;
  scale = next;
  place();
}

function measure() {
  if (!shown || !image.naturalWidth) return;
  const wasFit = scale === fit;
  fit = Math.min(stage.clientWidth / image.naturalWidth, stage.clientHeight / image.naturalHeight);
  if (wasFit || scale < fit) scale = fit;
  place();
}

const at = event => {
  const box = stage.getBoundingClientRect();
  return { x: event.clientX - box.left, y: event.clientY - box.top };
};
const middle = ([a, b]) => ({ x: (a.x + b.x) / 2, y: (a.y + b.y) / 2, gap: Math.hypot(a.x - b.x, a.y - b.y) });

stage.addEventListener('pointerdown', event => {
  stage.setPointerCapture(event.pointerId);
  if (fingers.size === 0) moved = 0;
  else moved = Infinity; // A pinch is never a tap.
  fingers.set(event.pointerId, at(event));
});
stage.addEventListener('pointermove', event => {
  const before = fingers.get(event.pointerId);
  if (!before || fingers.size > 2) return;
  const old = fingers.size === 2 ? middle([...fingers.values()]) : null;
  const now = at(event);
  fingers.set(event.pointerId, now);
  if (old) {
    const next = middle([...fingers.values()]);
    x += next.x - old.x;
    y += next.y - old.y;
    zoomAt(next.x, next.y, scale * next.gap / Math.max(1, old.gap));
  } else {
    moved += Math.hypot(now.x - before.x, now.y - before.y);
    x += now.x - before.x;
    y += now.y - before.y;
    place();
  }
});
stage.addEventListener('pointerup', event => {
  if (!fingers.delete(event.pointerId) || fingers.size > 0 || moved > TAP_MOVE) return;
  const tap = { time: event.timeStamp, ...at(event) };
  const twice = tap.time - lastTap.time < DOUBLE_TAP && Math.hypot(tap.x - lastTap.x, tap.y - lastTap.y) < 40;
  lastTap = twice ? { time: 0, x: 0, y: 0 } : tap;
  if (twice) zoomAt(tap.x, tap.y, scale > fit ? fit : fit * STEP_ZOOM);
});
stage.addEventListener('pointercancel', event => fingers.delete(event.pointerId));
stage.addEventListener('wheel', event => {
  event.preventDefault();
  const point = at(event);
  zoomAt(point.x, point.y, scale * Math.exp(-event.deltaY / 400));
}, { passive: false });
image.addEventListener('load', measure);
new ResizeObserver(measure).observe(stage);

// The phone's back button closes the view instead of leaving the page.
function hide() {
  shown = null;
  fingers.clear();
  image.removeAttribute('src');
  if (dialog.open) dialog.close();
}
addEventListener('popstate', hide);
const goBack = () => {
  if (!shown) return;
  hide(); // At once, so no picture outlives its card.
  history.back();
};
$('viewer-close').addEventListener('click', goBack);
dialog.addEventListener('cancel', event => { event.preventDefault(); goBack(); });

export function openViewer(card, closeLabel) {
  if (shown || !card.url) return;
  shown = card;
  fit = scale = 1;
  $('viewer-close').setAttribute('aria-label', closeLabel);
  history.pushState({ viewer: true }, '');
  dialog.showModal();
  refreshViewer(card);
}

/** Call after anything about the card changes, so the view never looks more current than the card. */
export function refreshViewer(card) {
  if (shown !== card) return;
  if (image.src !== card.url) image.src = card.url;
  image.alt = card.image.alt;
  $('viewer-title').textContent = card.title.textContent;
  $('viewer-status').textContent = [card.status.textContent, card.note.textContent].filter(Boolean).join(' · ');
  dialog.classList.toggle('old', card.problem !== null);
}

/** Call when a card goes away, such as when sharing is paused. */
export function closeViewer(card) {
  if (shown === card) goBack();
}

// Reloading the page while the view was open leaves its history entry behind.
if (history.state?.viewer) history.back();