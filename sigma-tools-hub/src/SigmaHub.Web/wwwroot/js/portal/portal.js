// Main page: search (accent-insensitive, AC-8/9), client format check (AC-4) and the idle sign-out timer (AC-13, ADR-002).
// Idle time is computed from timestamps, never by counting ticks (hidden tabs get their timers frozen), and the last
// activity is shared between hub tabs through localStorage (PM-2). The server cookie (10 min) stays the final guard.
(function () {
  'use strict';

  var root = document.getElementById('pt-root');
  if (!root) return;

  var ACTIVITY_KEY = 'hub.lastActivity';
  var CHANGED_KEY = 'hub.sessionChanged';
  var MARK_EVERY_MS = 1000;
  var CHECK_EVERY_MS = 15000;
  var TOUCH_EVERY_MS = 60 * 1000;

  var signedIn = root.getAttribute('data-signed-in') === 'true';
  var idleMs = (parseInt(root.getAttribute('data-idle-seconds'), 10) || 600) * 1000;

  // ---- storage (may be unavailable in private mode: fall back to this tab only) ---------------------------------
  function readStore(key) {
    try { return window.localStorage.getItem(key); } catch (e) { return null; }
  }
  function writeStore(key, value) {
    try { window.localStorage.setItem(key, String(value)); } catch (e) { /* per-tab fallback */ }
  }

  // ---- search (AC-8/9, ADR-006: matches the name in both languages) ------------------------------------------------
  function fold(text) {
    return String(text || '')
      .normalize('NFD')
      .replace(/[\u0300-\u036f]/g, '')
      .replace(/đ/g, 'd').replace(/Đ/g, 'D')
      .toLowerCase()
      .trim();
  }

  var search = document.getElementById('pt-search');
  var empty = document.getElementById('pt-empty');
  var tiles = Array.prototype.slice.call(root.querySelectorAll('.hub-tile'));
  tiles.forEach(function (t) {
    t.setAttribute('data-fold', fold(t.getAttribute('data-name')) + '\n' + fold(t.getAttribute('data-name-alt')));
  });

  // DOM order, so arrow keys follow the current sort
  function visibleTiles() {
    return Array.prototype.slice.call(root.querySelectorAll('.hub-tile:not(.d-none)'));
  }

  function applySearch() {
    var q = fold(search.value);
    var shown = 0;
    tiles.forEach(function (t) {
      var match = q === '' || t.getAttribute('data-fold').indexOf(q) !== -1;
      t.classList.toggle('d-none', !match);
      if (match) shown++;
    });
    Array.prototype.forEach.call(root.querySelectorAll('.hub-group'), function (g) {
      var count = g.querySelectorAll('.hub-tile:not(.d-none)').length;
      g.classList.toggle('d-none', count === 0);
      var badge = g.querySelector('.hub-group-count');
      if (badge) badge.textContent = q === '' ? badge.getAttribute('data-count') : String(count);
    });
    if (empty) empty.classList.toggle('d-none', !(q !== '' && shown === 0 && tiles.length > 0));
    var mode = root.getAttribute('data-sort');
    if (flat && mode && mode !== 'default') flat.classList.toggle('d-none', shown === 0);
  }

  // ---- sort: default (groups, admin order) / A–Z / Z–A, tiles glide to their new place (FLIP) ----------------------
  var SORT_KEY = 'hub.sort';
  var sortBar = document.getElementById('pt-sort');
  var groupsBox = document.getElementById('pt-groups');
  var flat = document.getElementById('pt-flat');
  var flatGrid = flat && flat.querySelector('.hub-grid');
  var home = tiles.map(function (t) { return t.parentNode; }); // original grid of each tile, in admin order
  var lang = (document.documentElement && document.documentElement.lang) || 'vi';
  var reduceMotion = window.matchMedia && window.matchMedia('(prefers-reduced-motion: reduce)').matches;

  function arrange(mode) {
    if (mode === 'default') {
      tiles.forEach(function (t, i) { home[i].appendChild(t); });
    } else {
      var sorted = tiles.slice().sort(function (a, b) {
        var c = a.getAttribute('data-name').localeCompare(b.getAttribute('data-name'), lang, { sensitivity: 'base', numeric: true });
        return mode === 'za' ? -c : c;
      });
      sorted.forEach(function (t) { flatGrid.appendChild(t); });
    }
    groupsBox.classList.toggle('d-none', mode !== 'default');
    flat.classList.toggle('d-none', mode === 'default');
    applySearch(); // refresh group visibility and counts for the new layout
  }

  function setSort(mode, animate) {
    if (['default', 'az', 'za'].indexOf(mode) === -1) mode = 'default';
    Array.prototype.forEach.call(sortBar.querySelectorAll('button[data-sort]'), function (b) {
      var on = b.getAttribute('data-sort') === mode;
      b.setAttribute('aria-pressed', on ? 'true' : 'false');
      b.classList.toggle('btn-primary', on);
      b.classList.toggle('btn-outline-secondary', !on);
    });
    root.setAttribute('data-sort', mode);
    if (!animate || reduceMotion || !tiles[0] || !tiles[0].animate) { arrange(mode); return; }

    var first = tiles.map(function (t) { return t.getBoundingClientRect(); });
    arrange(mode);
    tiles.forEach(function (t, i) {
      if (t.classList.contains('d-none')) return;
      var last = t.getBoundingClientRect();
      var dx = first[i].left - last.left, dy = first[i].top - last.top;
      if ((!dx && !dy) || !first[i].width) return;
      t.animate([{ transform: 'translate(' + dx + 'px,' + dy + 'px)' }, { transform: 'none' }],
        { duration: 450, easing: 'cubic-bezier(.2,.8,.2,1)', delay: Math.min(i * 12, 180) , fill: 'backwards' });
    });
  }

  if (sortBar && groupsBox && flatGrid) {
    sortBar.addEventListener('click', function (e) {
      var b = e.target.closest('button[data-sort]');
      if (!b || b.getAttribute('aria-pressed') === 'true') return;
      var mode = b.getAttribute('data-sort');
      writeStore(SORT_KEY, mode);
      setSort(mode, true);
    });
    var saved = readStore(SORT_KEY);
    if (saved && saved !== 'default') setSort(saved, false);
  }

  if (search) {
    search.addEventListener('input', applySearch);
    search.addEventListener('keydown', function (e) {
      if (e.key === 'Enter') {
        // Enter opens the first match in a new tab, like clicking it (D6)
        var first = visibleTiles()[0];
        if (first && search.value.trim() !== '') { e.preventDefault(); window.open(first.href, '_blank', 'noopener,noreferrer'); }
      } else if (e.key === 'Escape' && search.value !== '') {
        search.value = '';
        applySearch();
      } else if (e.key === 'ArrowDown') {
        var firstTile = visibleTiles()[0];
        if (firstTile) { e.preventDefault(); firstTile.focus(); }
      }
    });
  }

  // "/" focuses the search box from anywhere except while typing in a field
  document.addEventListener('keydown', function (e) {
    if (e.key !== '/' || e.ctrlKey || e.metaKey || e.altKey || !search) return;
    var tag = (document.activeElement && document.activeElement.tagName) || '';
    if (tag === 'INPUT' || tag === 'TEXTAREA' || tag === 'SELECT' || (document.activeElement && document.activeElement.isContentEditable)) return;
    e.preventDefault();
    search.focus();
    search.select();
  });

  // Arrow keys move between visible tiles in reading order; Up / Down jump by the number of columns
  var grid = document.getElementById('pt-grid');
  if (grid) {
    grid.addEventListener('keydown', function (e) {
      if (['ArrowLeft', 'ArrowRight', 'ArrowUp', 'ArrowDown', 'Home', 'End'].indexOf(e.key) === -1) return;
      var list = visibleTiles();
      var index = list.indexOf(document.activeElement);
      if (index === -1) return;
      var top = list[index].getBoundingClientRect().top;
      var columns = list.filter(function (t) { return Math.abs(t.getBoundingClientRect().top - top) < 4; }).length || 1;
      var next = index;
      if (e.key === 'ArrowRight') next = index + 1;
      else if (e.key === 'ArrowLeft') next = index - 1;
      else if (e.key === 'ArrowDown') next = index + columns;
      else if (e.key === 'ArrowUp') next = index - columns;
      else if (e.key === 'Home') next = 0;
      else if (e.key === 'End') next = list.length - 1;
      if (next < 0 && e.key === 'ArrowUp' && search) { e.preventDefault(); search.focus(); return; }
      next = Math.max(0, Math.min(list.length - 1, next));
      e.preventDefault();
      list[next].focus();
    });
  }

  // ---- code entry (AC-4: check in the browser, do not submit) -------------------------------------------------------
  var enter = document.getElementById('pt-enter');
  if (enter) {
    var digits = document.getElementById('pt-digits');
    var error = document.getElementById('pt-digits-error');
    enter.addEventListener('submit', function (e) {
      var v = (digits.value || '').trim();
      if (!/^\d{4}$/.test(v)) {
        e.preventDefault();
        digits.classList.add('is-invalid');
        error.textContent = hubT('Js.Portal.CodeFormat');
        error.classList.add('d-block');
        digits.focus();
        return;
      }
      digits.value = v;
      writeStore(CHANGED_KEY, Date.now());
    });
    // Digits only: typing, pasting or autofill of anything else is stripped on the spot (the server still validates)
    digits.addEventListener('beforeinput', function (e) {
      if (e.data && /\D/.test(e.data) && e.inputType && e.inputType.indexOf('insert') === 0 && e.inputType !== 'insertFromPaste') e.preventDefault();
    });
    digits.addEventListener('input', function () {
      var clean = (digits.value || '').replace(/\D/g, '').slice(0, 4);
      if (clean !== digits.value) digits.value = clean;
      digits.classList.remove('is-invalid'); error.classList.remove('d-block');
    });
  }

  // Any session change in another tab (enter, change person, auto sign-out) reloads this one.
  window.addEventListener('storage', function (e) {
    if (e.key === CHANGED_KEY) setTimeout(function () { window.location.reload(); }, 1500);
  });

  if (!signedIn) return;

  // ---- idle timer (signed-in only) ----------------------------------------------------------------------------------
  var lastActivity = Date.now();
  var lastMark = 0;
  var lastTouch = Date.now(); // GET / itself renewed the cookie
  var touchTimer = null;
  var activitySinceTouch = false;
  var leaving = false;

  function lastSharedActivity() {
    var stored = parseInt(readStore(ACTIVITY_KEY), 10);
    return isNaN(stored) ? lastActivity : Math.max(lastActivity, stored);
  }

  function markActivity() {
    var now = Date.now();
    if (now - lastMark < MARK_EVERY_MS) return;
    lastMark = now;
    // A tab coming back after the limit must not revive the session with this very event.
    if (now - lastSharedActivity() >= idleMs) { check(); return; }
    lastActivity = now;
    writeStore(ACTIVITY_KEY, now);
    scheduleTouch();
  }

  // /touch throttled leading + trailing, 1 minute (ADR-002): send now when the last touch is >= 1 minute old, otherwise
  // send once at lastTouch + 1 minute. The last touch therefore always follows the last activity, so the server cookie
  // expires within [last activity + 10, + 11] minutes and never before this timer (AC-14 b).
  function sendTouch() {
    touchTimer = null;
    if (leaving || !activitySinceTouch) return;
    activitySinceTouch = false;
    lastTouch = Date.now();
    HubApi.post('touch', null, { onUnauthorized: function () { window.location.reload(); } })
      .catch(function () { /* next activity retries */ });
  }

  function scheduleTouch() {
    activitySinceTouch = true;
    var wait = lastTouch + TOUCH_EVERY_MS - Date.now();
    if (wait <= 0) {
      if (touchTimer) clearTimeout(touchTimer);
      sendTouch();
    } else if (!touchTimer) {
      touchTimer = setTimeout(sendTouch, wait);
    }
  }

  function leave() {
    if (leaving) return;
    leaving = true;
    writeStore(CHANGED_KEY, Date.now());
    HubApi.post('leave?idle=true', null, { onUnauthorized: function () { } })
      .catch(function () { /* the server cookie expires on its own */ })
      .then(function () { window.location.reload(); });
  }

  function check() {
    if (!leaving && Date.now() - lastSharedActivity() >= idleMs) leave();
  }

  writeStore(ACTIVITY_KEY, lastActivity);
  ['pointerdown', 'keydown', 'touchstart', 'mousemove'].forEach(function (name) {
    document.addEventListener(name, markActivity, { passive: true, capture: true });
  });
  window.addEventListener('scroll', markActivity, { passive: true, capture: true });
  document.addEventListener('visibilitychange', function () { if (!document.hidden) check(); });
  window.addEventListener('focus', check);
  setInterval(check, CHECK_EVERY_MS);

  var leaveForm = document.getElementById('pt-leave');
  if (leaveForm) leaveForm.addEventListener('submit', function () { writeStore(CHANGED_KEY, Date.now()); });
})();
