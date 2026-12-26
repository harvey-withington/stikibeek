const $ = id => document.getElementById(id);
const KEY = 'stikibeek-key', LINK = '#pair=';
const form = $('pair'), code = $('pair-code'), name = $('pair-name');
let ready = false;

/** Proves to the PC that this phone is paired. */
export function authorization() {
  const key = localStorage.getItem(KEY);
  return key ? { Authorization: `Bearer ${key}` } : {};
}

function usualName(say) {
  const device = ['iPhone', 'iPad', 'Android'].find(d => navigator.userAgent.includes(d));
  return say(`pair_${device ?? 'other'}`);
}

/** The PC's QR code opens the page with the code after the #, which browsers never send anywhere. */
function readLink() {
  if (!location.hash.startsWith(LINK)) return;
  code.value = decodeURIComponent(location.hash.slice(LINK.length));
  history.replaceState(history.state, '', location.pathname);
}
addEventListener('hashchange', readLink);
readLink();

/**
 * Shows the form, or that the PC still has to answer.
 * @param standing what the PC said about this phone: Unknown or Waiting
 */
export function showPairing(standing, say, askPc, refresh) {
  if (!ready) {
    ready = true;
    $('pair-code-label').textContent = say('pair_code');
    $('pair-name-label').textContent = say('pair_name');
    $('pair-ask').textContent = say('pair_ask');
    name.value = usualName(say);
    form.addEventListener('submit', async event => {
      event.preventDefault();
      $('pair-ask').disabled = true;
      $('pair-problem').textContent = '';
      try {
        const response = await askPc({ code: code.value, name: name.value });
        if (response.ok) {
          localStorage.setItem(KEY, (await response.json()).key);
          code.value = '';
        } else $('pair-problem').textContent = say('pair_wrong');
      } catch {
        $('pair-problem').textContent = say('unreachable');
      } finally {
        $('pair-ask').disabled = false;
      }
      refresh();
    });
  }
  const waiting = standing === 'Waiting';
  form.hidden = waiting;
  return say(waiting ? 'pair_waiting' : localStorage.getItem(KEY) ? 'pair_gone' : 'pair_needed');
}

export function hidePairing() {
  form.hidden = true;
}
