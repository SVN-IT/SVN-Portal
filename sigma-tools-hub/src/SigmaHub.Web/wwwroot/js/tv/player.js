// Screen player (/tv, REQ-002 AC-19..27). ES5 only, no libraries: it must run in old TV browsers (LG webOS, Hisense VIDAA).
//
// Flow: every 30 s the page posts api/state with its token and the content picked on it. The server answers with the
// pairing code (TV not paired yet), the content to play (the admin's playlist, or the local pick) and a reload stamp.
// Content changes are applied when the current item ends (AC-22). The pick and the position are kept in localStorage,
// so switching the TV off and on brings back the same content (AC-26).
(function () {
  'use strict';

  var BASE = document.body.getAttribute('data-base') || '/';
  var POLL_MS = 30000;
  var RETRY_MS = 10000;
  var LOAD_TIMEOUT_MS = 20000;
  var BAR_MS = 5000;
  var K_TOKEN = 'hub.tv.token', K_PICK = 'hub.tv.pick', K_POS = 'hub.tv.pos', K_FS = 'hub.tv.fs';

  // This script's own versioned URL (asp-append-version): when the server has a newer one, a real page reload is needed.
  var self = document.currentScript || document.querySelector('script[src*="js/tv/player.js"]');
  var query = parseQuery(location.search);
  var preview = query.preview === '1';

  var state = {
    token: get(K_TOKEN),
    pick: readPick(),
    screen: null,
    locked: false,
    content: null,      // what is playing
    pending: null,      // newer content, applied at the end of the current item
    index: 0,
    el: null,           // current layer
    timer: null,
    watchdog: null,
    paused: false,
    failures: 0,
    reloadAt: undefined,
    resetAt: undefined,
    mode: 'boot',       // boot | play | idle | picker
    catalog: null,
    tab: 'playlist',
    loadedAt: new Date().getTime(),
    myPlayer: self ? self.getAttribute('src') : null,
    pollTimer: null,
    barTimer: null,
    wantFullscreen: get(K_FS) !== '0'
  };

  // A link like /tv?playlist=5 or /tv?media=12 plays that content (and remembers it unless it is an admin preview).
  if (query.playlist || query.media) {
    state.pick = { type: query.playlist ? 'playlist' : 'media', id: parseInt(query.playlist || query.media, 10) };
    if (!preview) set(K_PICK, JSON.stringify(state.pick));
  }

  var $ = function (id) { return document.getElementById(id); };
  var stage = $('tv-stage');

  // ---- helpers ---------------------------------------------------------------------------------------------------

  function t(key) {
    var dict = window.HubI18n || {};
    var text = dict.hasOwnProperty(key) ? dict[key] : key;
    var args = Array.prototype.slice.call(arguments, 1);
    return String(text).replace(/\{(\d+)\}/g, function (m, i) { return args[i] === undefined ? m : String(args[i]); });
  }
  function get(k) { try { return window.localStorage.getItem(k); } catch (e) { return null; } }
  function set(k, v) { try { if (v === null) window.localStorage.removeItem(k); else window.localStorage.setItem(k, v); } catch (e) { /* private mode */ } }
  function readPick() {
    try { var p = JSON.parse(get(K_PICK) || 'null'); return p && p.id ? p : null; } catch (e) { return null; }
  }
  function parseQuery(s) {
    var out = {};
    s.replace(/^\?/, '').split('&').forEach(function (pair) {
      if (!pair) return;
      var i = pair.indexOf('=');
      out[decodeURIComponent(i < 0 ? pair : pair.slice(0, i))] = i < 0 ? '' : decodeURIComponent(pair.slice(i + 1).replace(/\+/g, ' '));
    });
    return out;
  }
  function show(el, on) { if (el) { if (on) el.classList.remove('tv-hidden'); else el.classList.add('tv-hidden'); } }
  function esc(s) {
    return String(s == null ? '' : s).replace(/[&<>"']/g, function (c) {
      return { '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c];
    });
  }
  function fold(s) {
    s = String(s || '').toLowerCase();
    if (s.normalize) s = s.normalize('NFD').replace(/[̀-ͯ]/g, '');
    return s.replace(/đ/g, 'd');
  }
  function duration(sec) {
    sec = Math.round(sec || 0);
    var m = Math.floor(sec / 60), s = sec % 60;
    return m + ':' + (s < 10 ? '0' : '') + s;
  }
  function request(method, path, body, done) {
    var x = new XMLHttpRequest();
    x.open(method, BASE + path, true);
    x.setRequestHeader('Content-Type', 'application/json');
    x.setRequestHeader('X-Requested-With', 'XMLHttpRequest');
    x.timeout = 15000;
    x.onload = function () {
      if (x.status < 200 || x.status >= 300) return done(new Error('HTTP ' + x.status));
      var data;
      try { data = JSON.parse(x.responseText); } catch (e) { return done(e); }
      done(null, data);
    };
    x.onerror = x.ontimeout = function () { done(new Error('network')); };
    x.send(body ? JSON.stringify(body) : null);
  }

  // ---- server state ----------------------------------------------------------------------------------------------

  function poll() {
    clearTimeout(state.pollTimer);
    var item = state.content && state.content.items[state.index];
    request('POST', 'tv/api/state', {
      token: state.token,
      pickType: state.pick ? state.pick.type : null,
      pickId: state.pick ? state.pick.id : null,
      nowPlaying: state.mode === 'play' && item ? (state.content.name + ' · ' + item.name) : (state.mode === 'picker' ? t('Js.Tv.Choosing') : null)
    }, function (err, data) {
      state.pollTimer = setTimeout(poll, err ? RETRY_MS : POLL_MS);
      if (err) {
        if (state.mode === 'boot') idle(t('Js.Tv.Offline'), '');
        return;
      }
      onState(data);
    });
  }

  // Instant updates (Server-Sent Events): the server says "check" when an admin changes something; then ask for the state.
  // Old browsers without EventSource just keep the 30-second polling.
  var checkTimer = null;
  function listen() {
    if (!window.EventSource || preview) return;
    try {
      var es = new EventSource(BASE + 'tv/api/events');
      es.onmessage = function () {
        clearTimeout(checkTimer);
        // A small random delay so many TVs do not hit the server in the same millisecond.
        checkTimer = setTimeout(poll, 200 + Math.floor(Math.random() * 800));
      };
    } catch (e) { /* polling still works */ }
  }

  function onState(d) {
    if (d.token && d.token !== state.token) { state.token = d.token; set(K_TOKEN, d.token); }

    // A new release of the player: reload the page (the only case that drops browser full screen, see restart()).
    if (d.player && state.myPlayer && d.player !== state.myPlayer && !preview) { location.reload(); return; }
    // Remote reload (AC-17): the first value is the baseline, any later change restarts the player.
    // Remote restart (AC-17b): a full page reload. Only a new, non-empty value counts (an app restart clears the server's).
    if (state.resetAt === undefined) state.resetAt = d.resetAt || null;
    else if (d.resetAt && d.resetAt !== state.resetAt && !preview) { location.reload(); return; }
    if (state.reloadAt === undefined) state.reloadAt = d.reloadAt || null;
    else if ((d.reloadAt || null) !== state.reloadAt) { state.reloadAt = d.reloadAt || null; restart(); return; }

    state.screen = d.screen;
    state.locked = !!(d.screen && d.screen.locked);
    renderPairing(d);

    if (d.pickMissing && !preview) { state.pick = null; set(K_PICK, null); }

    var c = d.content;
    if (state.mode === 'picker') {
      // The admin just assigned a playlist to this screen: leave the picker.
      if (state.locked && c) start(c);
      return;
    }
    if (!c) {
      if (state.locked) idle(t('Js.Tv.Empty'), screenLabel());
      else openPicker();
      return;
    }
    if (!state.content || state.mode !== 'play') start(c);
    // Another playlist or file (the admin switched the screen, or a new pick): switch right away.
    else if (c.kind !== state.content.kind || c.id !== state.content.id) start(c);
    // Same playlist, edited: finish the current item first (AC-22).
    else if (c.key !== state.content.key) {
      state.pending = c;
      // A lone video loops forever: let it end once so the new content can start.
      if (state.el && state.el.tagName === 'VIDEO' && state.el.loop) state.el.loop = false;
      // Nothing is running that would end on its own (paused, or a single image): switch now.
      if (state.paused || !state.timer && !(state.el && state.el.tagName === 'VIDEO')) advance();
    }
  }

  function screenLabel() {
    var s = state.screen;
    return s ? s.name + (s.location ? ' · ' + s.location : '') : '';
  }

  function renderPairing(d) {
    show($('tv-pair'), !!d.code);
    if (d.code) $('tv-pair-code').textContent = d.code.slice(0, 3) + ' ' + d.code.slice(3);
    var nameBox = $('tv-screen-name');
    show(nameBox, !!d.screen);
    if (d.screen) nameBox.textContent = t('Js.Tv.ScreenName', screenLabel());
    show($('tv-locked'), state.locked);
    show($('tv-pick-btn'), !state.locked);
    if (state.mode === 'idle' && d.code) $('tv-idle-sub').textContent = t('Js.Tv.PairLine', d.code);
  }

  // ---- playback --------------------------------------------------------------------------------------------------

  function start(content) {
    state.content = content;
    state.pending = null;
    state.failures = 0;
    state.paused = false;
    var pos = (get(K_POS) || '').split('|');
    state.index = pos[0] === content.key ? Math.min(parseInt(pos[1], 10) || 0, Math.max(0, content.items.length - 1)) : 0;
    setMode('play');
    stage.style.backgroundColor = content.background || '#000';
    if (!content.items.length) { idle(t('Js.Tv.Empty'), screenLabel() || content.name); return; }
    play(state.index);
  }

  function setMode(mode) {
    state.mode = mode;
    document.body.classList.remove('tv-boot');
    show($('tv-picker'), mode === 'picker');
    show($('tv-idle'), mode === 'idle');
    show(stage, mode === 'play');
    if (mode !== 'play') { clearTimers(); removeLayers(); show($('tv-unmute'), false); }
    if (mode === 'play' || mode === 'idle') document.body.classList.add('tv-nocursor');
    else document.body.classList.remove('tv-nocursor');
  }

  function idle(text, sub) {
    setMode('idle');
    $('tv-idle-text').textContent = text;
    $('tv-idle-sub').textContent = sub || '';
  }

  function clearTimers() {
    clearTimeout(state.timer); state.timer = null;
    clearTimeout(state.watchdog); state.watchdog = null;
  }

  function removeLayers(keep) {
    var layers = stage.querySelectorAll('.tv-layer');
    for (var i = 0; i < layers.length; i++) {
      if (layers[i] === keep) continue;
      if (layers[i].tagName === 'VIDEO') { try { layers[i].pause(); layers[i].removeAttribute('src'); layers[i].load(); } catch (e) { /* ignore */ } }
      if (layers[i].parentNode) layers[i].parentNode.removeChild(layers[i]);
    }
    if (!keep) state.el = null;
  }

  function play(i) {
    clearTimers();
    var c = state.content;
    var item = c.items[i];
    state.index = i;
    if (!preview) set(K_POS, c.key + '|' + i);
    show($('tv-sound-btn'), item.kind === 'video');
    $('tv-bar-title').textContent = c.name + (c.items.length > 1 ? ' · ' + (i + 1) + '/' + c.items.length : '') + ' · ' + item.name;

    var el = document.createElement(item.kind === 'video' ? 'video' : 'img');
    el.className = 'tv-layer' + (c.transition === 'fade' ? ' tv-fade' : '');
    el.style.objectFit = item.fit || 'contain';
    el.setAttribute('alt', '');
    var shown = false;
    function ready() {
      if (shown || state.content !== c) return;
      shown = true;
      clearTimeout(state.watchdog);
      state.failures = 0;
      reveal(el);
      schedule(item, el);
    }
    function failed() {
      if (state.content !== c || state.index !== i) return;
      clearTimers();
      if (el.parentNode) el.parentNode.removeChild(el);
      state.failures++;
      // Every item failed in a row: wait on the idle screen and try again in a minute (AC-23).
      if (state.failures >= c.items.length) {
        idle(t('Js.Tv.CannotPlay'), c.name);
        state.timer = setTimeout(function () { start(state.pending || c); }, 60000);
        return;
      }
      state.timer = setTimeout(advance, 500);
    }
    state.watchdog = setTimeout(failed, LOAD_TIMEOUT_MS);

    if (item.kind === 'video') {
      el.setAttribute('playsinline', '');
      el.setAttribute('webkit-playsinline', '');
      el.preload = 'auto';
      el.muted = !!item.muted;
      el.addEventListener('playing', ready);
      el.addEventListener('error', failed);
      el.addEventListener('ended', function () { if (state.content === c && state.index === i) advance(); });
      el.src = BASE + item.src;
      stage.appendChild(el);
      startVideo(el, item);
    } else {
      el.onload = ready;
      el.onerror = failed;
      stage.appendChild(el);
      el.src = BASE + item.src;
    }
  }

  // Browsers refuse sound before someone presses a key (AC-25): try with sound, fall back to muted + "Sound on" button.
  function startVideo(v, item) {
    var p;
    try { p = v.play(); } catch (e) { p = null; }
    if (p && typeof p.then === 'function') {
      p.then(null, function () {
        if (v.muted) return;
        v.muted = true;
        show($('tv-unmute'), true);
        try { v.play(); } catch (e) { /* the watchdog skips it */ }
      });
    }
    if (!item.muted) show($('tv-unmute'), false);
  }

  function reveal(el) {
    var old = state.el;
    state.el = el;
    // Force a style flush so the fade runs from 0.
    void el.offsetWidth;
    el.classList.add('tv-on');
    var fade = el.classList.contains('tv-fade');
    // Only the layer still on screen cleans up: after a fast skip, an older timer must not remove the newer layer.
    setTimeout(function () { if (state.el === el) removeLayers(el); }, fade ? 900 : 0);
    if (old && old.tagName === 'VIDEO') { try { old.pause(); } catch (e) { /* ignore */ } }
  }

  function schedule(item, el) {
    if (state.paused) { if (el.tagName === 'VIDEO') el.pause(); return; }
    var c = state.content;
    if (item.kind === 'video') {
      // A single video loops by itself; a duration cuts it short.
      if (c.items.length === 1 && !item.duration) el.loop = !state.pending;
      if (item.duration) state.timer = setTimeout(advance, item.duration * 1000);
      return;
    }
    // A single picture just stays; it still checks for new content at every poll.
    if (c.items.length === 1 && !state.pending) return;
    state.timer = setTimeout(advance, (item.duration || c.imageSeconds || 10) * 1000);
  }

  function advance(step) {
    clearTimers();
    // Once a day, around 3 am, reload the page between two items to keep long-running TV browsers healthy (AC-24).
    var now = new Date();
    if (now.getHours() === 3 && now.getTime() - state.loadedAt > 3600000 && !preview) { restart(); return; }
    if (state.pending) { start(state.pending); return; }
    var c = state.content;
    if (!c || !c.items.length) return;
    var n = c.items.length;
    play(((state.index + (step || 1)) % n + n) % n);
  }

  function togglePause() {
    state.paused = !state.paused;
    $('tv-pause').innerHTML = state.paused ? '&#9654;' : '&#10074;&#10074;';
    var el = state.el;
    if (state.paused) {
      clearTimers();
      if (el && el.tagName === 'VIDEO') el.pause();
    } else if (state.pending) {
      advance();
    } else if (el) {
      if (el.tagName === 'VIDEO') { try { el.play(); } catch (e) { /* ignore */ } }
      schedule(state.content.items[state.index], el);
    }
  }

  function soundOn() {
    show($('tv-unmute'), false);
    var el = state.el;
    if (el && el.tagName === 'VIDEO') {
      el.muted = false;
      try { el.play(); } catch (e) { /* ignore */ }
    }
  }

  // Single pictures and lone looping videos never call advance(): reload them from here, a bit later in the night hour.
  setInterval(function () {
    var now = new Date();
    if (!preview && now.getHours() === 3 && now.getMinutes() >= 30 && now.getTime() - state.loadedAt > 3600000) restart();
  }, 60000);

  // "Reload" without reloading the page: a page reload makes the browser leave full screen, and only a key press can bring
  // it back (browser rule). Dropping every media element and fetching everything again clears a stuck video or a
  // leaking decoder just as well, and the TV stays full screen.
  function restart() {
    clearTimers();
    removeLayers();
    state.content = null;
    state.pending = null;
    state.catalog = null;
    state.paused = false;
    state.failures = 0;
    state.loadedAt = new Date().getTime();
    $('tv-pause').innerHTML = '&#10074;&#10074;';
    idle(t('Js.Tv.Loading'), '');
    poll();
  }

  // ---- picker ----------------------------------------------------------------------------------------------------

  function openPicker() {
    setMode('picker');
    show($('tv-picker-back'), !!(state.content && state.content.items.length));
    if (!state.catalog) loadCatalog();
    else renderGrid();
  }

  function loadCatalog() {
    request('GET', 'tv/api/catalog', null, function (err, data) {
      if (err) { $('tv-grid').innerHTML = '<p class="tv-note">' + esc(t('Js.Tv.Offline')) + '</p>'; return; }
      state.catalog = data;
      renderGrid();
      focusFirst();
    });
  }

  function focusFirst() {
    var first = document.querySelector('#tv-grid .tv-card');
    if (first && document.activeElement !== $('tv-search')) { try { first.focus(); } catch (e) { /* ignore */ } }
  }

  function renderGrid() {
    var cat = state.catalog;
    if (!cat) return;
    var q = fold($('tv-search').value);
    var html = [];
    var list = state.tab === 'playlist' ? cat.playlists : cat.media;
    for (var i = 0; i < list.length; i++) {
      var x = list[i];
      if (state.tab !== 'playlist' && x.kind !== state.tab) continue;
      if (q && fold(x.name + ' ' + (x.tags || '')).indexOf(q) < 0) continue;
      var type = state.tab === 'playlist' ? 'playlist' : 'media';
      var meta = type === 'playlist'
        ? t('Js.Tv.PlaylistMeta', x.count, duration(x.seconds))
        : x.kind === 'video' ? t('Js.Tv.Video') + (x.durationSec ? ' · ' + duration(x.durationSec) : '')
        : x.kind === 'pdf' ? t('Js.Tv.PdfMeta', x.pages) : t('Js.Tv.Image');
      var current = state.pick && state.pick.type === type && state.pick.id === x.id;
      html.push('<button type="button" class="tv-card" role="listitem" data-type="' + type + '" data-id="' + x.id + '">' +
        '<span class="tv-card-thumb"' + (x.thumb ? ' style="background-image:url(\'' + esc(BASE + x.thumb) + '\')"' : '') + '>' +
        (x.thumb ? '' : '<span class="tv-card-glyph">' + (type === 'playlist' ? '&#9776;' : x.kind === 'video' ? '&#9654;' : x.kind === 'pdf' ? '&#9636;' : '&#9635;') + '</span>') +
        (current ? '<span class="tv-card-kind">' + esc(t('Js.Tv.Current')) + '</span>' : '') +
        '</span><span class="tv-card-name">' + esc(x.name) + '</span><span class="tv-card-meta">' + esc(meta) + '</span></button>');
    }
    $('tv-grid').innerHTML = html.join('');
    show($('tv-empty'), html.length === 0);
  }

  function choose(type, id) {
    state.pick = { type: type, id: id };
    if (!preview) set(K_PICK, JSON.stringify(state.pick));
    state.content = null;
    idle(t('Js.Tv.Loading'), '');
    enterFullscreen();
    poll();
  }

  // ---- controls --------------------------------------------------------------------------------------------------

  function showBar() {
    if (state.mode !== 'play') return;
    show($('tv-bar'), true);
    document.body.classList.remove('tv-nocursor');
    clearTimeout(state.barTimer);
    state.barTimer = setTimeout(hideBar, BAR_MS);
  }
  function hideBar() {
    show($('tv-bar'), false);
    if (state.mode === 'play' || state.mode === 'idle') document.body.classList.add('tv-nocursor');
  }
  function barVisible() { return !$('tv-bar').classList.contains('tv-hidden'); }

  function isFullscreen() { return !!(document.fullscreenElement || document.webkitFullscreenElement); }
  function enterFullscreen() {
    if (!state.wantFullscreen || isFullscreen()) return;
    var d = document.documentElement;
    var fn = d.requestFullscreen || d.webkitRequestFullscreen;
    if (fn) { try { var p = fn.call(d); if (p && p.then) p.then(null, function () {}); } catch (e) { /* not allowed here */ } }
  }
  function toggleFullscreen() {
    if (isFullscreen()) {
      state.wantFullscreen = false;
      set(K_FS, '0');
      var fn = document.exitFullscreen || document.webkitExitFullscreen;
      if (fn) fn.call(document);
    } else {
      state.wantFullscreen = true;
      set(K_FS, null);
      enterFullscreen();
    }
  }

  function act(name) {
    if (name === 'prev') advance(-1);
    else if (name === 'next') advance(1);
    else if (name === 'pause') togglePause();
    else if (name === 'sound') soundOn();
    else if (name === 'fullscreen') toggleFullscreen();
    else if (name === 'pick' && !state.locked) { hideBar(); openPicker(); }
  }

  document.addEventListener('click', function (e) {
    var target = e.target;
    while (target && target !== document.body) {
      if (target.getAttribute && target.getAttribute('data-act')) { act(target.getAttribute('data-act')); showBar(); return; }
      if (target.classList && target.classList.contains('tv-card')) { choose(target.getAttribute('data-type'), parseInt(target.getAttribute('data-id'), 10)); return; }
      if (target.classList && target.classList.contains('tv-tab')) { selectTab(target.getAttribute('data-tab')); return; }
      if (target.id === 'tv-unmute') { soundOn(); return; }
      if (target.id === 'tv-picker-back') { start(state.content); return; }
      target = target.parentNode;
    }
    // A click on the picture: first one goes fullscreen (needs a user gesture), then it shows the controls.
    enterFullscreen();
    if (barVisible()) hideBar(); else showBar();
  });

  document.addEventListener('mousemove', function () { if (state.mode === 'play') showBar(); });

  document.addEventListener('keydown', function (e) {
    var k = e.keyCode;
    if (state.mode === 'picker') {
      if ((k === 27 || k === 461 || k === 10009) && state.content && state.content.items.length) { e.preventDefault(); start(state.content); }
      return;
    }
    if (state.mode !== 'play') return;
    enterFullscreen();
    if (!barVisible()) {
      // Left / right skip right away; any other key just wakes the bar up (TV remotes: OK = 13, Back = 461 on LG).
      if (k === 37) advance(-1);
      else if (k === 39) advance(1);
      else if (k === 32) togglePause();
      if (k !== 37 && k !== 39) e.preventDefault();
      showBar();
      if (k === 13) { var first = document.querySelector('#tv-bar .tv-btn'); if (first) first.focus(); }
      return;
    }
    if (k === 27 || k === 461 || k === 10009) { e.preventDefault(); hideBar(); return; }
    showBar();
  });

  function selectTab(tab) {
    state.tab = tab;
    var tabs = document.querySelectorAll('.tv-tab');
    for (var i = 0; i < tabs.length; i++) {
      var on = tabs[i].getAttribute('data-tab') === tab;
      if (on) tabs[i].classList.add('tv-on'); else tabs[i].classList.remove('tv-on');
      tabs[i].setAttribute('aria-selected', on ? 'true' : 'false');
    }
    renderGrid();
  }

  $('tv-search').addEventListener('input', renderGrid);

  // ---- boot ------------------------------------------------------------------------------------------------------

  if (query.pick === '1') openPicker();
  else idle(t('Js.Tv.Loading'), '');
  poll();
  listen();

  window.HubTv = { state: state, advance: advance, poll: poll, restart: restart };
})();
