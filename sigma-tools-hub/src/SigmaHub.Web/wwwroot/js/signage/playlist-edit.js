// Playlist editor (/admin/playlists/{id}, REQ-002 AC-9..13): add files from the library, drag (or up/down) to reorder,
// per-item time / fit / sound, playlist settings. Everything is saved in one request; preview saves first.
// "Replace file" uploads a new version of a library item in place (a corrected PDF): every playlist using it follows.
(function () {
  'use strict';

  var S = window.HubSignage;
  var U = window.HubUpload;
  var $ = function (id) { return document.getElementById(id); };
  var ID = parseInt($('pe-page').getAttribute('data-id'), 10);
  var libModal = new bootstrap.Modal($('pe-lib'));
  var state = { items: [], library: null, picked: [], dirty: false, dragFrom: null };
  var FITS = ['contain', 'cover', 'fill'];

  function setDirty(on) {
    state.dirty = on;
    $('pe-dirty').classList.toggle('d-none', !on);
  }

  function load() {
    return HubApi.getJson('admin/playlists/api/' + ID).then(function (res) {
      if (!res.success) throw new Error(res.error);
      var d = res.data;
      $('pe-title').textContent = d.name;
      $('pe-name').value = d.name;
      $('pe-seconds').value = d.imageSeconds;
      $('pe-transition').value = d.transition;
      $('pe-background').value = d.background;
      state.items = d.items;
      renderScreens(d.screens);
      render();
      setDirty(false);
    }).catch(function (err) { notyf.error(err.message); });
  }

  function renderScreens(screens) {
    $('pe-screens').innerHTML = screens.length
      ? screens.map(function (s) { return '<span class="badge bg-label-success me-1 mb-1"><i class="icon-base ti tabler-device-tv icon-12px me-1"></i>' + S.esc(s) + '</span>'; }).join('')
      : '<span class="small text-body-secondary">' + S.esc(hubT('Js.Playlists.NoScreenHint')) + '</span> <a class="small" href="' + HubApi.url('admin/screens') + '">' + S.esc(hubT('Js.Playlists.GoScreens')) + '</a>';
  }

  function imageSeconds() { return parseInt($('pe-seconds').value, 10) || 10; }

  function total() {
    return state.items.reduce(function (sum, it) {
      if (it.kind === 'video') return sum + (it.durationSec || it.mediaSeconds || 0);
      return sum + (it.durationSec || imageSeconds()) * (it.kind === 'pdf' ? it.pages || 1 : 1);
    }, 0);
  }

  function render() {
    $('pe-empty').classList.toggle('d-none', state.items.length > 0);
    $('pe-total').textContent = hubT('Js.Playlists.Total', state.items.length, S.duration(total()));
    var fitLabels = { contain: hubT('Js.Playlists.Fit.contain'), cover: hubT('Js.Playlists.Fit.cover'), fill: hubT('Js.Playlists.Fit.fill') };
    $('pe-items').innerHTML = state.items.map(function (it, i) {
      var video = it.kind === 'video', pdf = it.kind === 'pdf';
      var placeholder = video ? hubT('Js.Playlists.ToEnd') : String(imageSeconds());
      var meta = it.busy || [U.kindLabel(it), U.lengthLabel(it)].filter(Boolean).join(' · ');
      var hint = video ? hubT('Js.Playlists.CutHint') : pdf ? hubT('Js.Playlists.PageSecondsHint') : hubT('Js.Playlists.SecondsHint');
      return '<li class="hub-pl-item" draggable="true" data-i="' + i + '">' +
        '<span class="hub-pl-handle" title="' + S.esc(hubT('Js.Playlists.Drag')) + '"><i class="icon-base ti tabler-grip-vertical"></i></span>' +
        '<span class="hub-pl-num">' + (i + 1) + '</span>' +
        '<span class="hub-pl-mini"' + (it.thumb ? ' style="background-image:url(\'' + S.esc(HubApi.url(it.thumb)) + '\')"' : '') + '>' +
          (it.thumb ? '' : '<i class="icon-base ti ' + U.kindIcon(it) + '"></i>') + '</span>' +
        '<div class="hub-pl-info"><div class="fw-medium text-heading text-truncate" title="' + S.esc(it.name) + '">' + S.esc(it.name) + '</div>' +
          '<div class="small ' + (it.busy ? 'text-primary' : 'text-body-secondary') + '">' + S.esc(meta) + '</div></div>' +
        '<div class="hub-pl-opts">' +
          '<div class="input-group input-group-sm" style="width: 130px;" title="' + S.esc(hint) + '">' +
            '<input type="number" class="form-control" min="1" step="1" data-field="durationSec" value="' + (it.durationSec || '') + '" placeholder="' + S.esc(placeholder) + '" aria-label="' + S.esc(hubT('Js.Playlists.Seconds')) + '">' +
            '<span class="input-group-text">' + S.esc(pdf ? hubT('Js.Playlists.SecPerPage') : hubT('Js.Playlists.Sec')) + '</span></div>' +
          '<select class="form-select form-select-sm" style="width: 120px;" data-field="fit" aria-label="' + S.esc(hubT('Js.Playlists.FitLabel')) + '">' +
            FITS.map(function (f) { return '<option value="' + f + '"' + (it.fit === f ? ' selected' : '') + '>' + S.esc(fitLabels[f]) + '</option>'; }).join('') + '</select>' +
          (video ? '<div class="form-check form-switch mb-0" title="' + S.esc(hubT('Js.Playlists.SoundHint')) + '"><input class="form-check-input" type="checkbox" data-field="sound" id="pe-snd-' + i + '"' + (it.muted ? '' : ' checked') + '>' +
            '<label class="form-check-label small" for="pe-snd-' + i + '">' + S.esc(hubT('Js.Playlists.Sound')) + '</label></div>' : '') +
        '</div>' +
        '<div class="hub-pl-btns">' +
          '<button type="button" class="btn btn-icon btn-sm btn-text-secondary" data-act="replace" title="' + S.esc(hubT('Js.Media.Replace')) + '" aria-label="' + S.esc(hubT('Js.Media.Replace')) + '"' + (it.busy ? ' disabled' : '') + '><i class="icon-base ti tabler-file-upload"></i></button>' +
          '<button type="button" class="btn btn-icon btn-sm btn-text-secondary" data-act="up" aria-label="' + S.esc(hubT('Js.Playlists.Up')) + '"' + (i === 0 ? ' disabled' : '') + '><i class="icon-base ti tabler-chevron-up"></i></button>' +
          '<button type="button" class="btn btn-icon btn-sm btn-text-secondary" data-act="down" aria-label="' + S.esc(hubT('Js.Playlists.Down')) + '"' + (i === state.items.length - 1 ? ' disabled' : '') + '><i class="icon-base ti tabler-chevron-down"></i></button>' +
          '<button type="button" class="btn btn-icon btn-sm btn-text-danger" data-act="remove" aria-label="' + S.esc(hubT('Js.Playlists.Remove')) + '"><i class="icon-base ti tabler-x"></i></button>' +
        '</div></li>';
    }).join('');
  }

  function move(from, to) {
    if (to < 0 || to >= state.items.length || from === to) return;
    var it = state.items.splice(from, 1)[0];
    state.items.splice(to, 0, it);
    setDirty(true);
    render();
  }

  function save() {
    var name = $('pe-name').value.trim();
    if (!name) {
      $('pe-name').classList.add('is-invalid');
      $('pe-name').focus();
      return Promise.reject(new Error(hubT('Js.Playlists.NameRequired')));
    }
    $('pe-name').classList.remove('is-invalid');
    return HubApi.postJson('admin/playlists/api/' + ID, {
      name: name,
      imageSeconds: imageSeconds(),
      transition: $('pe-transition').value,
      background: $('pe-background').value,
      items: state.items.map(function (it) {
        return { mediaId: it.mediaId, durationSec: it.durationSec || null, fit: it.fit, muted: !!it.muted };
      })
    }).then(function (res) {
      if (!res.success) throw new Error(res.error);
      $('pe-title').textContent = name;
      setDirty(false);
      return res;
    });
  }

  // ---- library picker --------------------------------------------------------------------------------------------

  function openLibrary() {
    state.picked = [];
    $('pe-lib-search').value = '';
    renderLibrary();
    libModal.show();
    HubApi.getJson('admin/media/api').then(function (res) {
      if (!res.success) throw new Error(res.error);
      state.library = res.data;
      renderLibrary();
    }).catch(function (err) { notyf.error(err.message); });
  }

  function renderLibrary() {
    var grid = $('pe-lib-grid');
    if (!state.library) { grid.innerHTML = '<div class="text-center py-5 w-100"><div class="spinner-border text-primary" role="status"></div></div>'; return; }
    var q = S.fold($('pe-lib-search').value), kind = $('pe-lib-kind').value;
    var rows = state.library.filter(function (r) {
      return (!kind || r.kind === kind) && (!q || S.fold(r.name + ' ' + r.tags.join(' ')).indexOf(q) >= 0);
    });
    grid.innerHTML = rows.map(function (r) {
      var order = state.picked.indexOf(r.id);
      return '<div class="hub-media-card' + (order >= 0 ? ' is-selected' : '') + '">' +
        '<button type="button" class="hub-media-thumb" data-id="' + r.id + '" aria-pressed="' + (order >= 0) + '" aria-label="' + S.esc(hubT('Js.Media.Select', r.name)) + '"' +
          (r.thumb ? ' style="background-image:url(\'' + S.esc(HubApi.url(r.thumb)) + '\')"' : '') + '>' +
          (r.thumb ? '' : '<i class="icon-base ti ' + U.kindIcon(r) + ' icon-32px"></i>') +
          '<span class="hub-media-check">' + (order >= 0 ? order + 1 : '') + '</span>' +
          '<span class="badge ' + U.kindTone(r) + ' hub-media-kind">' + S.esc([U.kindLabel(r), U.lengthLabel(r)].filter(Boolean).join(' · ')) + '</span>' +
        '</button><div class="px-2 py-2 small fw-medium text-truncate" title="' + S.esc(r.name) + '">' + S.esc(r.name) + '</div></div>';
    }).join('');
    var empty = $('pe-lib-empty');
    empty.classList.toggle('d-none', rows.length > 0);
    empty.textContent = state.library.length ? hubT('Js.Media.NoMatch') : hubT('Js.Media.Empty');
    $('pe-lib-count').textContent = hubT('Js.Media.Selected', state.picked.length);
    $('pe-lib-add').disabled = state.picked.length === 0;
  }

  function addPicked() {
    var byId = {};
    state.library.forEach(function (r) { byId[r.id] = r; });
    state.picked.forEach(function (id) {
      var r = byId[id];
      if (!r) return;
      state.items.push({ mediaId: r.id, durationSec: null, fit: 'contain', muted: true, name: r.name, kind: r.kind, thumb: r.thumb, src: r.src, mediaSeconds: r.durationSec, pages: r.pages });
    });
    libModal.hide();
    setDirty(true);
    render();
  }

  // ---- replace file ----------------------------------------------------------------------------------------------

  // Uploads a new version of the item's library file. Saved on the server at once (all playlists using it follow);
  // the rows here just take the new picture, kind and length, unsaved edits to the list stay as they are.
  function replaceFile(i) {
    var it = state.items[i];
    U.chooseOne(function (file) {
      var mediaId = it.mediaId;
      var mark = function (text) {
        state.items.forEach(function (x) { if (x.mediaId === mediaId) x.busy = text; });
        render();
      };
      U.prepare(file, 0, function (text) { mark(text); }).then(function (info) {
        return U.send('admin/media/api/' + mediaId + '/replace', info, 0, function (pct) { mark(hubT('Js.Media.Uploading', Math.round(pct))); });
      }).then(function (res) {
        var r = res.data;
        state.items.forEach(function (x) {
          if (x.mediaId !== mediaId) return;
          x.name = r.name; x.kind = r.kind; x.thumb = r.thumb; x.src = r.src; x.mediaSeconds = r.durationSec; x.pages = r.pages;
        });
        state.library = null;
        mark(null);
        notyf.success(res.message);
      }).catch(function (err) {
        mark(null);
        notyf.error(err.message);
      });
    });
  }

  // ---- events ----------------------------------------------------------------------------------------------------

  var list = $('pe-items');
  list.addEventListener('click', function (e) {
    var b = e.target.closest('[data-act]');
    if (!b) return;
    var i = parseInt(b.closest('.hub-pl-item').getAttribute('data-i'), 10);
    var act = b.getAttribute('data-act');
    if (act === 'up') move(i, i - 1);
    else if (act === 'down') move(i, i + 1);
    else if (act === 'remove') { state.items.splice(i, 1); setDirty(true); render(); }
    else if (act === 'replace') replaceFile(i);
  });
  list.addEventListener('change', function (e) {
    var f = e.target.getAttribute('data-field');
    if (!f) return;
    var it = state.items[parseInt(e.target.closest('.hub-pl-item').getAttribute('data-i'), 10)];
    if (f === 'durationSec') it.durationSec = parseInt(e.target.value, 10) > 0 ? parseInt(e.target.value, 10) : null;
    else if (f === 'fit') it.fit = e.target.value;
    else if (f === 'sound') it.muted = !e.target.checked;
    setDirty(true);
    $('pe-total').textContent = hubT('Js.Playlists.Total', state.items.length, S.duration(total()));
  });

  // Drag and drop (mouse); the up / down buttons do the same from the keyboard.
  list.addEventListener('dragstart', function (e) {
    var li = e.target.closest && e.target.closest('.hub-pl-item');
    if (!li) return;
    state.dragFrom = parseInt(li.getAttribute('data-i'), 10);
    li.classList.add('is-dragging');
    e.dataTransfer.effectAllowed = 'move';
    try { e.dataTransfer.setData('text/plain', String(state.dragFrom)); } catch (err) { /* old browsers */ }
  });
  list.addEventListener('dragover', function (e) {
    if (state.dragFrom === null) return;
    e.preventDefault();
    var li = e.target.closest('.hub-pl-item');
    Array.prototype.forEach.call(list.children, function (c) { c.classList.toggle('is-over', c === li); });
  });
  list.addEventListener('drop', function (e) {
    e.preventDefault();
    var li = e.target.closest('.hub-pl-item');
    if (li && state.dragFrom !== null) move(state.dragFrom, parseInt(li.getAttribute('data-i'), 10));
  });
  list.addEventListener('dragend', function () {
    state.dragFrom = null;
    Array.prototype.forEach.call(list.children, function (c) { c.classList.remove('is-over', 'is-dragging'); });
  });

  ['pe-name', 'pe-seconds', 'pe-transition', 'pe-background'].forEach(function (id) {
    $(id).addEventListener('input', function () { setDirty(true); if (id === 'pe-seconds') render(); });
  });

  $('pe-save').addEventListener('click', function () {
    save().then(function (res) { notyf.success(res.message); }).catch(function (err) { notyf.error(err.message); });
  });
  $('pe-preview').addEventListener('click', function () {
    // Open the tab now (a later window.open would be blocked as a popup), then point it at the player once saved.
    var w = window.open('about:blank', '_blank');
    var go = function () { if (w) w.location.href = S.playerUrl('playlist', ID, true); };
    if (!state.dirty) { go(); return; }
    save().then(go).catch(function (err) { if (w) w.close(); notyf.error(err.message); });
  });
  $('pe-add').addEventListener('click', openLibrary);
  $('pe-lib-search').addEventListener('input', renderLibrary);
  $('pe-lib-kind').addEventListener('change', renderLibrary);
  $('pe-lib-grid').addEventListener('click', function (e) {
    var b = e.target.closest('[data-id]');
    if (!b) return;
    var id = parseInt(b.getAttribute('data-id'), 10);
    var i = state.picked.indexOf(id);
    if (i >= 0) state.picked.splice(i, 1); else state.picked.push(id);
    renderLibrary();
  });
  $('pe-lib-add').addEventListener('click', addPicked);
  window.addEventListener('beforeunload', function (e) {
    if (state.dirty) { e.preventDefault(); e.returnValue = ''; }
  });

  load();
})();
