import { openViewer, refreshViewer, closeViewer } from './viewer.js';
import { authorization, showPairing, hidePairing } from './pair.js';

const INTERVAL = 2000, TIMEOUT = 25000;
const cards = new Map();
let text = {};

const $ = id => document.getElementById(id);
const say = (key, value = '') => (text[key] ?? key).replace('{0}', () => value);

function age(seconds) {
  if (seconds < 60) return say('seconds', seconds);
  if (seconds < 3600) return say('minutes', Math.floor(seconds / 60));
  return say('hours', Math.floor(seconds / 3600));
}

function add(parent, tag, name) {
  const element = document.createElement(tag);
  if (name) element.className = name;
  parent.append(element);
  return element;
}

function makeCard(id) {
  const root = add($('cards'), 'section', 'card');
  const head = add(root, 'div', 'head');
  const card = {
    root,
    title: add(head, 'div', 'title'), status: add(head, 'div', 'status'), note: add(head, 'div', 'note'),
    view: add(root, 'button', 'view'), due: 0,
    url: null, tag: '', capturedAt: null, changedAt: null, problem: null, mayBeFrozen: false
  };
  card.image = add(card.view, 'img');
  card.view.type = 'button';
  card.view.onclick = () => openViewer(card, say('close'));
  cards.set(id, card);
  return card;
}

// Redrawn every second, so the age keeps growing even if the PC stops answering.
function describe(card) {
  const since = time => age(Math.max(0, Math.round((Date.now() - time) / 1000)));
  card.root.classList.toggle('old', card.problem !== null);
  const parts = [];
  if (card.problem) parts.push(say(card.problem));
  else if (!card.capturedAt) parts.push(say('loading'));
  if (card.capturedAt) parts.push(say(card.problem ? 'lastPicture' : 'captured', since(card.capturedAt)));
  if (card.capturedAt && !card.problem) {
    parts.push(card.changedAt ? say('changed', since(card.changedAt)) : say('noChangeSeen'));
  }
  card.status.textContent = parts.join(' · ');
  card.note.textContent = card.mayBeFrozen && !card.problem ? say('mayBeFrozen') : '';
  refreshViewer(card);
}

function request(url, options = {}) {
  return fetch(url, { cache: 'no-store', signal: AbortSignal.timeout(TIMEOUT), headers: authorization(), ...options });
}

const askToPair = details => request('/api/pair', {
  method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(details)
});

async function updateFrame(win) {
  const card = cards.get(win.id) ?? makeCard(win.id);
  card.title.textContent = card.image.alt = win.name;
  if (Date.now() < card.due) return;
  const response = await request(`/api/frame/${win.id}?known=${encodeURIComponent(card.tag)}`);
  // Allows for the time between rounds, so an interval of one round isn't stretched to two.
  card.due = Date.now() + win.seconds * 1000 - INTERVAL / 2;
  if (!response.ok) {
    card.problem = 'status_Closed';
    return;
  }
  const header = name => response.headers.get(`X-Stikibeek-${name}`);
  const when = name => header(name) === null ? null : Date.now() - Number(header(name)) * 1000;
  if (response.status === 200) {
    const url = URL.createObjectURL(await response.blob());
    const before = card.url;
    card.image.src = card.url = url;
    refreshViewer(card);
    if (before) URL.revokeObjectURL(before);
    card.tag = header('Tag') ?? '';
  }
  const status = header('Status');
  card.problem = status === 'Ok' ? null : `status_${status}`;
  card.capturedAt = when('Captured-Ago');
  card.changedAt = when('Changed-Ago');
  card.mayBeFrozen = header('May-Be-Frozen') !== null;
  describe(card);
}

function removeCards(keep) {
  for (const [id, card] of cards) {
    if (keep.has(id)) continue;
    closeViewer(card);
    if (card.url) URL.revokeObjectURL(card.url);
    card.root.remove();
    cards.delete(id);
  }
}

async function update() {
  const response = await request('/api/state');
  if (response.status === 401) {
    removeCards(new Set());
    $('version').textContent = '';
    $('message').textContent = showPairing(response.headers.get('X-Stikibeek-Pairing'), say, askToPair, tick);
    return;
  }
  if (!response.ok) throw new Error(String(response.status));
  const state = await response.json();
  hidePairing();
  $('version').textContent = state.newer ? say('newer', state.newer) : say('version', state.version);
  if (state.paused) {
    removeCards(new Set());
    $('message').textContent = say('paused');
    return;
  }
  removeCards(new Set(state.windows.map(w => w.id)));
  $('message').textContent = state.notRunning.length ? say('notRunning', state.notRunning.join(', '))
    : state.windows.length ? '' : say('nothingShared');
  // Side by side, so one slow app doesn't hold up the others.
  const results = await Promise.allSettled(state.windows.map(updateFrame));
  if (results.some(r => r.status === 'rejected')) throw new Error('frame');
}

function markNotUpdating() {
  for (const card of cards.values()) {
    card.problem = 'notUpdating';
    card.due = 0;
  }
}

let running = false;
async function tick() {
  if (running || document.hidden) return;
  running = true;
  try {
    if (!text.captured) text = await (await request('/strings.json')).json();
    await update();
  } catch {
    // The only text that can't come from the PC, because the PC may never have answered.
    $('message').textContent = text.unreachable ?? 'Can’t reach the PC. Retrying…';
    markNotUpdating();
  } finally {
    running = false;
    cards.forEach(describe);
  }
}

document.addEventListener('visibilitychange', () => {
  if (document.hidden) return;
  // Until the PC answers, whatever is on screen is from before the page was hidden.
  markNotUpdating();
  cards.forEach(describe);
  tick();
});
setInterval(tick, INTERVAL);
setInterval(() => cards.forEach(describe), 1000);
tick();
