// Screens (/admin/screens, REQ-002 AC-14..18): pair a TV with the code it shows, choose its playlist right in the list,
// see who is online and what plays, reload a TV remotely, unpair. The list refreshes itself every 20 seconds.
(function () {
  'use strict';

  var S = window.HubSignage;
  var $ = function (id) { return document.getElementById(id); };
  var modal = new bootstrap.Modal($('sc-modal'));
  var state = { rows: [], playlists: [], editingId: null };

  function load() {
    return HubApi.getJson('admin/screens/api').then(function (res) {
      if (!res.success) throw new Error(res.error);
      state.rows = res.data;
      state.playlists = res.playlists;
      var online = state.rows.filter(function (r) { return r.online; }).length;
      $('sc-summary').textContent = hubT('Js.Screens.Summary', state.rows.length, online);
      render();
    }).catch(function (err) {
      $('sc-tbody').innerHTML = '<tr><td colspan="5" class="text-center text-danger py-5">' + S.esc(err.message) + '</td></tr>';
    });
  }

  function playlistOptions(selected) {
    return '<option value="">' + S.esc(hubT('Js.Screens.PickOnTv')) + '</option>' +
      state.playlists.map(function (p) {
        return '<option value="' + p.id + '"' + (p.id === selected ? ' selected' : '') + '>' + S.esc(p.name) + '</option>';
      }).join('');
  }

  function render() {
    if (!state.rows.length) {
      $('sc-tbody').innerHTML = '<tr><td colspan="5" class="text-center text-body-secondary py-5">' + S.esc(hubT('Js.Screens.Empty')) + '</td></tr>';
      return;
    }
    $('sc-tbody').innerHTML = state.rows.map(function (r) {
      return '<tr data-id="' + r.id + '">' +
        '<td><div class="d-flex align-items-center gap-3"><span class="avatar avatar-sm"><span class="avatar-initial rounded ' + (r.online ? 'bg-label-success' : 'bg-label-secondary') + '">' +
          '<i class="icon-base ti tabler-device-tv"></i></span></span><div class="min-w-0"><div class="fw-medium text-heading">' + S.esc(r.name) + '</div>' +
          '<div class="small text-body-secondary">' + S.esc([r.location, r.device].filter(Boolean).join(' · ')) + '</div></div></div></td>' +
        '<td>' + (r.online
          ? '<span class="badge bg-label-success">' + S.esc(hubT('Js.Screens.Online')) + '</span>'
          : '<span class="badge bg-label-secondary">' + S.esc(hubT('Js.Screens.Offline')) + '</span>') +
          '<div class="small text-body-secondary mt-1">' + S.esc(r.lastSeenAt ? hubT('Js.Screens.LastSeen', S.dateTime(r.lastSeenAt)) : hubT('Js.Screens.NeverSeen')) + '</div></td>' +
        '<td><select class="form-select form-select-sm" data-act="playlist" data-id="' + r.id + '" aria-label="' + S.esc(hubT('Js.Screens.PlaylistFor', r.name)) + '">' +
          playlistOptions(r.playlistId) + '</select></td>' +
        '<td class="small">' + (r.online && r.nowPlaying ? S.esc(r.nowPlaying) : '<span class="text-body-secondary">-</span>') + '</td>' +
        '<td><div class="d-flex gap-1">' +
          S.actionButton('reload', r.id, 'btn-label-primary', 'tabler-refresh', hubT('Js.Screens.Reload')) +
          S.actionButton('reset', r.id, 'btn-label-info', 'tabler-power', hubT('Js.Screens.Reset')) +
          S.actionButton('edit', r.id, 'btn-label-warning', 'tabler-pencil', hubT('Js.Common.Edit')) +
          S.actionButton('delete', r.id, 'btn-label-danger', 'tabler-unlink', hubT('Js.Screens.Unpair')) +
        '</div></td></tr>';
    }).join('');
  }

  function find(id) { return state.rows.filter(function (r) { return r.id === id; })[0]; }

  function openForm(id) {
    var r = id ? find(id) : null;
    state.editingId = r ? r.id : null;
    $('sc-modal-title').textContent = r ? hubT('Js.Screens.EditTitle') : hubT('Js.Screens.AddTitle');
    $('sc-code-group').classList.toggle('d-none', !!r);
    $('sc-code').value = '';
    $('sc-code').classList.remove('is-invalid');
    $('sc-name').value = r ? r.name : '';
    $('sc-name').classList.remove('is-invalid');
    $('sc-location').value = r ? r.location || '' : '';
    $('sc-playlist').innerHTML = playlistOptions(r ? r.playlistId : null);
    modal.show();
    setTimeout(function () { (r ? $('sc-name') : $('sc-code')).focus(); }, 300);
  }

  function submit(e) {
    e.preventDefault();
    var code = $('sc-code').value.replace(/\D/g, '');
    if (!state.editingId && code.length !== 6) { $('sc-code').classList.add('is-invalid'); $('sc-code').focus(); return; }
    if (!$('sc-name').value.trim()) { $('sc-name').classList.add('is-invalid'); $('sc-name').focus(); return; }
    var body = {
      code: code,
      name: $('sc-name').value,
      location: $('sc-location').value,
      playlistId: $('sc-playlist').value ? parseInt($('sc-playlist').value, 10) : null
    };
    HubApi.postJson(state.editingId ? 'admin/screens/api/' + state.editingId : 'admin/screens/api/pair', body).then(function (res) {
      if (!res.success) throw new Error(res.error);
      modal.hide();
      notyf.success(res.message);
      load();
    }).catch(function (err) { notyf.error(err.message); });
  }

  function setPlaylist(id, value) {
    var r = find(id);
    HubApi.postJson('admin/screens/api/' + id, { name: r.name, location: r.location, playlistId: value ? parseInt(value, 10) : null }).then(function (res) {
      if (!res.success) throw new Error(res.error);
      notyf.success(hubT('Js.Screens.Assigned', r.name));
      load();
    }).catch(function (err) { notyf.error(err.message); load(); });
  }

  function reload(id) {
    HubApi.postJson('admin/screens/api/' + id + '/reload').then(function (res) {
      if (!res.success) throw new Error(res.error);
      notyf.success(res.message);
    }).catch(function (err) { notyf.error(err.message); });
  }

  // Full page reload: picks up a new look after a deploy, but the TV browser leaves full screen. Ask first.
  function reset(id) {
    var r = find(id);
    if (!r) return;
    HubConfirm.danger({ title: hubT('Js.Screens.ResetTitle'), html: hubT('Js.Screens.ResetBody', '<strong>' + S.esc(r.name) + '</strong>'), confirmText: hubT('Js.Screens.Reset') }).then(function (ok) {
      if (!ok) return;
      HubApi.postJson('admin/screens/api/' + id + '/reset').then(function (res) {
        if (!res.success) throw new Error(res.error);
        notyf.success(res.message);
      }).catch(function (err) { notyf.error(err.message); });
    });
  }

  function unpair(id) {
    var r = find(id);
    if (!r) return;
    HubConfirm.danger({ title: hubT('Js.Screens.UnpairTitle'), html: hubT('Js.Screens.UnpairBody', '<strong>' + S.esc(r.name) + '</strong>'), confirmText: hubT('Js.Screens.Unpair') }).then(function (ok) {
      if (!ok) return;
      HubApi.postJson('admin/screens/api/' + id + '/delete').then(function (res) {
        if (!res.success) throw new Error(res.error);
        notyf.success(res.message);
        load();
      }).catch(function (err) { notyf.error(err.message); });
    });
  }

  $('sc-add').addEventListener('click', function () { openForm(null); });
  $('sc-reload').addEventListener('click', load);
  $('sc-form').addEventListener('submit', submit);
  $('sc-code').addEventListener('input', function () {
    var d = this.value.replace(/\D/g, '').slice(0, 6);
    this.value = d.length > 3 ? d.slice(0, 3) + ' ' + d.slice(3) : d;
  });
  $('sc-tbody').addEventListener('change', function (e) {
    if (e.target.getAttribute('data-act') === 'playlist') setPlaylist(parseInt(e.target.getAttribute('data-id'), 10), e.target.value);
  });
  $('sc-tbody').addEventListener('click', function (e) {
    var b = e.target.closest('button[data-act]');
    if (!b) return;
    var id = parseInt(b.getAttribute('data-id'), 10);
    var act = b.getAttribute('data-act');
    if (act === 'reload') reload(id);
    else if (act === 'reset') reset(id);
    else if (act === 'edit') openForm(id);
    else if (act === 'delete') unpair(id);
  });

  // Live status; skipped while the admin is choosing in a dropdown or a dialog is open.
  setInterval(function () {
    var active = document.activeElement;
    if (document.hidden || document.querySelector('.modal.show') || (active && active.tagName === 'SELECT')) return;
    load();
  }, 20000);

  load();
})();
