// Signage library (/admin/media, REQ-002 AC-1..7, AC-12). Files are uploaded one at a time with a progress bar; the
// preparing and sending is in upload.js (a PDF stays one library item, its pages are made in the browser, AC-3).
(function () {
  'use strict';

  var S = window.HubSignage;
  var $ = function (id) { return document.getElementById(id); };
  var el = {
    summary: $('md-summary'), storageText: $('md-storage-text'), storageBar: $('md-storage-bar'), drop: $('md-drop'), file: $('md-file'),
    dropHint: $('md-drop-hint'), pdfPlaylist: $('md-pdf-playlist'), queue: $('md-queue'), search: $('md-search'), kind: $('md-kind'),
    tag: $('md-tag'), grid: $('md-grid'), empty: $('md-empty'), selbar: $('md-selbar'), selcount: $('md-selcount'),
    form: $('md-form'), name: $('md-name'), tags: $('md-tags'), tagList: $('md-tag-list'),
    slideForm: $('md-slide-form'), slideName: $('md-slide-name'), slideHint: $('md-slide-hint')
  };
  var modal = new bootstrap.Modal($('md-modal'));
  var slideModal = new bootstrap.Modal($('md-slide-modal'));
  var U = window.HubUpload;
  var state = { rows: [], selected: [], editingId: null, maxFile: 0, maxTotal: 0, used: 0, busy: false };

  // ---- list ------------------------------------------------------------------------------------------------------

  function load() {
    return HubApi.getJson('admin/media/api').then(function (res) {
      if (!res.success) throw new Error(res.error);
      state.rows = res.data;
      state.maxFile = res.maxFileBytes;
      state.maxTotal = res.maxTotalBytes;
      state.used = res.usedBytes;
      var known = {};
      state.rows.forEach(function (r) { known[r.id] = true; });
      state.selected = state.selected.filter(function (id) { return known[id]; });
      renderStorage();
      fillTags();
      render();
    }).catch(function (err) {
      el.summary.textContent = '';
      el.grid.innerHTML = '<p class="text-danger text-center py-5 w-100">' + S.esc(err.message) + '</p>';
    });
  }

  function renderStorage() {
    var count = function (kind) { return state.rows.filter(function (r) { return r.kind === kind; }).length; };
    el.summary.textContent = hubT('Js.Media.Summary', state.rows.length, count('image'), count('video'), count('pdf'));
    var pct = state.maxTotal ? Math.min(100, state.used / state.maxTotal * 100) : 0;
    el.storageText.textContent = S.bytes(state.used) + ' / ' + S.bytes(state.maxTotal);
    el.storageBar.style.width = pct.toFixed(1) + '%';
    el.storageBar.className = 'progress-bar ' + (pct > 90 ? 'bg-danger' : pct > 75 ? 'bg-warning' : '');
    el.dropHint.textContent = hubT('Js.Media.DropHint', S.bytes(state.maxFile));
  }

  function allTags() {
    var seen = {}, out = [];
    state.rows.forEach(function (r) {
      r.tags.forEach(function (t) { var k = t.toLowerCase(); if (!seen[k]) { seen[k] = true; out.push(t); } });
    });
    return out.sort(function (a, b) { return a.localeCompare(b); });
  }

  function fillTags() {
    var tags = allTags();
    var current = el.tag.value;
    el.tag.innerHTML = '<option value="">' + S.esc(hubT('Js.Media.TagAll')) + '</option>' +
      tags.map(function (t) { return '<option value="' + S.esc(t) + '">' + S.esc(t) + '</option>'; }).join('');
    el.tag.value = tags.indexOf(current) >= 0 ? current : '';
    el.tagList.innerHTML = tags.map(function (t) { return '<option value="' + S.esc(t) + '"></option>'; }).join('');
  }

  function visibleRows() {
    var q = S.fold(el.search.value), kind = el.kind.value, tag = el.tag.value.toLowerCase();
    return state.rows.filter(function (r) {
      if (kind && r.kind !== kind) return false;
      if (tag && !r.tags.some(function (t) { return t.toLowerCase() === tag; })) return false;
      return !q || S.fold(r.name + ' ' + r.tags.join(' ')).indexOf(q) >= 0;
    });
  }

  function render() {
    var rows = visibleRows();
    el.grid.innerHTML = rows.map(card).join('');
    el.empty.classList.toggle('d-none', rows.length > 0);
    el.empty.textContent = state.rows.length ? hubT('Js.Media.NoMatch') : hubT('Js.Media.Empty');
    renderSelection();
  }

  function card(r) {
    var order = state.selected.indexOf(r.id);
    var meta = [];
    if (U.lengthLabel(r)) meta.push(U.lengthLabel(r));
    else if (r.width && r.height) meta.push(r.width + '×' + r.height);
    meta.push(S.bytes(r.sizeBytes));
    var used = r.playlists.length
      ? '<div class="small text-body-secondary text-truncate" title="' + S.esc(r.playlists.join(', ')) + '"><i class="icon-base ti tabler-list-details icon-14px me-1"></i>' + S.esc(r.playlists.join(', ')) + '</div>'
      : '<div class="small text-body-secondary">' + S.esc(hubT('Js.Media.Unused')) + '</div>';
    return '<div class="hub-media-card' + (order >= 0 ? ' is-selected' : '') + '" data-id="' + r.id + '">' +
      '<button type="button" class="hub-media-thumb" data-act="select" data-id="' + r.id + '" aria-pressed="' + (order >= 0) + '" aria-label="' + S.esc(hubT('Js.Media.Select', r.name)) + '"' +
        (r.thumb ? ' style="background-image:url(\'' + S.esc(HubApi.url(r.thumb)) + '\')"' : '') + '>' +
        (r.thumb ? '' : '<i class="icon-base ti ' + U.kindIcon(r) + ' icon-32px"></i>') +
        '<span class="hub-media-check">' + (order >= 0 ? order + 1 : '') + '</span>' +
        '<span class="badge ' + U.kindTone(r) + ' hub-media-kind">' + S.esc(U.kindLabel(r)) + '</span>' +
      '</button>' +
      '<div class="p-3">' +
        '<div class="fw-medium text-heading text-truncate" title="' + S.esc(r.name) + '">' + S.esc(r.name) + '</div>' +
        '<div class="small text-body-secondary mb-1">' + S.esc(meta.join(' · ')) + '</div>' +
        (r.tags.length ? '<div class="mb-1">' + r.tags.map(function (t) { return '<span class="badge bg-label-secondary me-1">' + S.esc(t) + '</span>'; }).join('') + '</div>' : '') +
        used +
        '<div class="d-flex gap-1 mt-2">' +
          S.actionButton('preview', r.id, 'btn-label-primary', 'tabler-player-play', hubT('Js.Media.Preview')) +
          S.actionButton('edit', r.id, 'btn-label-warning', 'tabler-pencil', hubT('Js.Common.Edit')) +
          S.actionButton('replace', r.id, 'btn-label-info', 'tabler-file-upload', hubT('Js.Media.Replace')) +
          (r.kind === 'pdf' ? '<a class="btn btn-icon btn-sm btn-label-secondary" href="' + S.esc(HubApi.url(r.src)) + '" download="' + S.esc(r.name + '.pdf') +
            '" title="' + S.esc(hubT('Js.Media.Download')) + '" aria-label="' + S.esc(hubT('Js.Media.Download')) + '"><i class="icon-base ti tabler-download"></i></a>' : '') +
          S.actionButton('delete', r.id, 'btn-label-danger', 'tabler-trash', hubT('Js.Common.Delete')) +
        '</div>' +
      '</div></div>';
  }

  function renderSelection() {
    var n = state.selected.length;
    el.selbar.classList.toggle('d-none', n === 0);
    el.selbar.classList.toggle('d-flex', n > 0);
    el.selcount.textContent = hubT('Js.Media.Selected', n);
  }

  function find(id) { return state.rows.filter(function (r) { return r.id === id; })[0]; }

  // ---- upload ----------------------------------------------------------------------------------------------------

  function addFiles(list) {
    var files = Array.prototype.slice.call(list || []);
    if (!files.length) return;
    files.forEach(function (f) { enqueue(f); });
    if (!state.busy) runQueue();
  }

  var queue = [];
  // A queued job uploads a new file, or a new version of library item replaceId.
  function enqueue(file, replaceId) {
    var li = document.createElement('li');
    li.className = 'list-group-item';
    li.innerHTML = '<div class="d-flex justify-content-between gap-2 small"><span class="text-truncate fw-medium"></span><span class="text-nowrap hub-q-status"></span></div>' +
      '<div class="progress mt-2" style="height: 6px;"><div class="progress-bar" style="width: 0%;"></div></div>';
    var target = replaceId ? find(replaceId) : null;
    li.querySelector('.text-truncate').textContent = target ? hubT('Js.Media.Replacing', target.name, file.name) : file.name;
    li.querySelector('.hub-q-status').textContent = hubT('Js.Media.Waiting');
    el.queue.prepend(li);
    el.queue.classList.remove('d-none');
    queue.push({ file: file, li: li, replaceId: replaceId || null });
  }

  function status(job, text, pct, tone) {
    job.li.querySelector('.hub-q-status').textContent = text;
    var bar = job.li.querySelector('.progress-bar');
    if (pct != null) bar.style.width = pct + '%';
    if (tone) bar.className = 'progress-bar bg-' + tone;
  }

  function runQueue() {
    var job = queue.shift();
    if (!job) {
      state.busy = false;
      load();
      return;
    }
    state.busy = true;
    process(job).then(function () { runQueue(); }, function (err) {
      status(job, err.message, 100, 'danger');
      job.li.classList.add('text-danger');
      runQueue();
    });
  }

  function process(job) {
    var report = function (text, pct, tone) { status(job, text, pct, tone); };
    return U.prepare(job.file, state.maxFile, report).then(function (info) {
      var url = job.replaceId ? 'admin/media/api/' + job.replaceId + '/replace' : 'admin/media/api';
      return U.send(url, info, state.maxFile, function (pct) { status(job, Math.round(pct) + '%', pct); }).then(function (res) {
        status(job, info.kind === 'pdf' ? hubT('Js.Media.PdfDone', info.pages.length) : hubT('Js.Media.Done'), 100, 'success');
        // Finished rows leave the queue after a moment; failed ones stay so the admin can read why.
        var li = job.li;
        setTimeout(function () { li.remove(); if (!el.queue.children.length) el.queue.classList.add('d-none'); }, 6000);
        if (job.replaceId) notyf.success(res.message);
        else if (info.kind === 'pdf' && el.pdfPlaylist.checked) return playlistFor(res.id, job.file.name);
      });
    });
  }

  // A new PDF gets its own playlist of the same name, ready to be given to a screen (one PDF = one show).
  function playlistFor(mediaId, fileName) {
    var name = fileName.replace(/\.[^.]+$/, '').slice(0, 100);
    return HubApi.postJson('admin/playlists/api', { name: name, mediaIds: [mediaId] }).then(function (res) {
      if (!res.success) throw new Error(res.error);
      notyf.success(hubT('Js.Media.PdfPlaylistMade', name));
    }, function (err) {
      notyf.error(err.message);
    });
  }

  function replace(id) {
    U.chooseOne(function (file) {
      enqueue(file, id);
      if (!state.busy) runQueue();
    });
  }

  // ---- actions ---------------------------------------------------------------------------------------------------

  function toggleSelect(id) {
    var i = state.selected.indexOf(id);
    if (i >= 0) state.selected.splice(i, 1); else state.selected.push(id);
    render();
  }

  function openEdit(id) {
    var r = find(id);
    if (!r) return;
    state.editingId = id;
    el.name.value = r.name;
    el.name.classList.remove('is-invalid');
    el.tags.value = r.tags.join(', ');
    modal.show();
  }

  function saveEdit(e) {
    e.preventDefault();
    if (!el.name.value.trim()) { el.name.classList.add('is-invalid'); el.name.focus(); return; }
    HubApi.postJson('admin/media/api/' + state.editingId, { name: el.name.value, tags: el.tags.value }).then(function (res) {
      if (!res.success) throw new Error(res.error);
      modal.hide();
      notyf.success(res.message);
      load();
    }).catch(function (err) { notyf.error(err.message); });
  }

  function remove(ids) {
    var rows = ids.map(find).filter(Boolean);
    if (!rows.length) return;
    var used = {};
    rows.forEach(function (r) { r.playlists.forEach(function (p) { used[p] = true; }); });
    var playlists = Object.keys(used);
    var html = rows.length === 1
      ? hubT('Js.Media.DeleteOne', '<strong>' + S.esc(rows[0].name) + '</strong>')
      : hubT('Js.Media.DeleteMany', rows.length);
    if (playlists.length) html += '<br><br>' + hubT('Js.Media.DeleteUsed', '<strong>' + S.esc(playlists.join(', ')) + '</strong>');
    HubConfirm.danger({ title: hubT('Js.Media.DeleteTitle'), html: html }).then(function (ok) {
      if (!ok) return;
      HubApi.postJson('admin/media/api/delete', { ids: ids }).then(function (res) {
        if (!res.success) throw new Error(res.error);
        notyf.success(res.message);
        state.selected = state.selected.filter(function (id) { return ids.indexOf(id) < 0; });
        load();
      }).catch(function (err) { notyf.error(err.message); });
    });
  }

  function openSlide() {
    if (!state.selected.length) return;
    el.slideName.value = '';
    el.slideName.classList.remove('is-invalid');
    el.slideHint.textContent = hubT('Js.Media.SlideHint', state.selected.length);
    slideModal.show();
    setTimeout(function () { el.slideName.focus(); }, 300);
  }

  function makeSlide(e) {
    e.preventDefault();
    var name = el.slideName.value.trim();
    if (!name) { el.slideName.classList.add('is-invalid'); return; }
    HubApi.postJson('admin/playlists/api', { name: name, mediaIds: state.selected }).then(function (res) {
      if (!res.success) throw new Error(res.error);
      window.location.href = HubApi.url('admin/playlists/' + res.id);
    }).catch(function (err) { notyf.error(err.message); });
  }

  // ---- events ----------------------------------------------------------------------------------------------------

  el.file.addEventListener('change', function () { addFiles(el.file.files); el.file.value = ''; });
  ['dragenter', 'dragover'].forEach(function (t) {
    el.drop.addEventListener(t, function (e) { e.preventDefault(); el.drop.classList.add('is-over'); });
  });
  ['dragleave', 'drop'].forEach(function (t) {
    el.drop.addEventListener(t, function (e) { e.preventDefault(); el.drop.classList.remove('is-over'); });
  });
  el.drop.addEventListener('drop', function (e) { addFiles(e.dataTransfer && e.dataTransfer.files); });
  // Dropping a file anywhere else must not navigate away from the page.
  window.addEventListener('dragover', function (e) { e.preventDefault(); });
  window.addEventListener('drop', function (e) { e.preventDefault(); });
  window.addEventListener('beforeunload', function (e) {
    if (state.busy) { e.preventDefault(); e.returnValue = ''; }
  });

  el.search.addEventListener('input', render);
  el.kind.addEventListener('change', render);
  el.tag.addEventListener('change', render);
  $('md-reload').addEventListener('click', load);
  $('md-clearsel').addEventListener('click', function () { state.selected = []; render(); });
  $('md-delsel').addEventListener('click', function () { remove(state.selected.slice()); });
  $('md-slide').addEventListener('click', openSlide);
  el.form.addEventListener('submit', saveEdit);
  el.slideForm.addEventListener('submit', makeSlide);

  el.grid.addEventListener('click', function (e) {
    var b = e.target.closest('[data-act]');
    if (!b) return;
    var id = parseInt(b.getAttribute('data-id'), 10);
    var act = b.getAttribute('data-act');
    if (act === 'select') toggleSelect(id);
    else if (act === 'preview') window.open(S.playerUrl('media', id, true), '_blank', 'noopener');
    else if (act === 'edit') openEdit(id);
    else if (act === 'replace') replace(id);
    else if (act === 'delete') remove([id]);
  });

  load();
})();
