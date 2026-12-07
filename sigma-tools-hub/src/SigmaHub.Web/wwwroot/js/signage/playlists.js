// Playlist list (/admin/playlists, REQ-002 AC-8): create (then open the editor), preview, duplicate, delete.
(function () {
  'use strict';

  var S = window.HubSignage;
  var $ = function (id) { return document.getElementById(id); };
  var modal = new bootstrap.Modal($('pl-modal'));
  var state = { rows: [] };

  function load() {
    return HubApi.getJson('admin/playlists/api').then(function (res) {
      if (!res.success) throw new Error(res.error);
      state.rows = res.data;
      $('pl-summary').textContent = hubT('Js.Playlists.Summary', state.rows.length);
      render();
    }).catch(function (err) {
      $('pl-tbody').innerHTML = '<tr><td colspan="5" class="text-center text-danger py-5">' + S.esc(err.message) + '</td></tr>';
    });
  }

  function render() {
    var q = S.fold($('pl-search').value);
    var rows = state.rows.filter(function (r) { return !q || S.fold(r.name).indexOf(q) >= 0; });
    if (!rows.length) {
      $('pl-tbody').innerHTML = '<tr><td colspan="5" class="text-center text-body-secondary py-5">' +
        S.esc(state.rows.length ? hubT('Js.Playlists.NoMatch') : hubT('Js.Playlists.Empty')) + '</td></tr>';
      return;
    }
    $('pl-tbody').innerHTML = rows.map(function (r) {
      var edit = HubApi.url('admin/playlists/' + r.id);
      return '<tr data-id="' + r.id + '">' +
        '<td><a href="' + edit + '" class="hub-pl-thumb"' + (r.thumb ? ' style="background-image:url(\'' + S.esc(HubApi.url(r.thumb)) + '\')"' : '') + ' aria-hidden="true" tabindex="-1">' +
          (r.thumb ? '' : '<i class="icon-base ti tabler-slideshow"></i>') + '</a></td>' +
        '<td><a href="' + edit + '" class="fw-medium text-heading">' + S.esc(r.name) + '</a>' +
          '<div class="small text-body-secondary">' + S.esc(hubT('Js.Common.UpdatedAt', S.dateTime(r.updatedAt))) + '</div></td>' +
        '<td>' + S.esc(hubT('Js.Playlists.Items', r.count)) + '<div class="small text-body-secondary">' + S.esc(S.duration(r.seconds)) + '</div></td>' +
        '<td>' + (r.screens.length
          ? r.screens.map(function (s) { return '<span class="badge bg-label-success me-1 mb-1"><i class="icon-base ti tabler-device-tv icon-12px me-1"></i>' + S.esc(s) + '</span>'; }).join('')
          : '<span class="text-body-secondary small">' + S.esc(hubT('Js.Playlists.NoScreen')) + '</span>') + '</td>' +
        '<td><div class="d-flex gap-1">' +
          S.actionButton('edit', r.id, 'btn-label-warning', 'tabler-pencil', hubT('Js.Common.Edit')) +
          S.actionButton('preview', r.id, 'btn-label-primary', 'tabler-player-play', hubT('Js.Media.Preview')) +
          S.actionButton('duplicate', r.id, 'btn-label-info', 'tabler-copy', hubT('Js.Tools.Duplicate')) +
          S.actionButton('delete', r.id, 'btn-label-danger', 'tabler-trash', hubT('Js.Common.Delete')) +
        '</div></td></tr>';
    }).join('');
  }

  function find(id) { return state.rows.filter(function (r) { return r.id === id; })[0]; }

  function create(e) {
    e.preventDefault();
    var name = $('pl-name').value.trim();
    if (!name) { $('pl-name').classList.add('is-invalid'); return; }
    HubApi.postJson('admin/playlists/api', { name: name }).then(function (res) {
      if (!res.success) throw new Error(res.error);
      window.location.href = HubApi.url('admin/playlists/' + res.id);
    }).catch(function (err) { notyf.error(err.message); });
  }

  function duplicate(id) {
    HubApi.postJson('admin/playlists/api/' + id + '/duplicate').then(function (res) {
      if (!res.success) throw new Error(res.error);
      notyf.success(res.message);
      load();
    }).catch(function (err) { notyf.error(err.message); });
  }

  function remove(id) {
    var r = find(id);
    if (!r) return;
    if (r.screens.length) { notyf.error(hubT('Js.Playlists.InUse', r.screens.join(', '))); return; }
    HubConfirm.danger({ title: hubT('Js.Playlists.DeleteTitle'), html: hubT('Js.Playlists.DeleteBody', '<strong>' + S.esc(r.name) + '</strong>') }).then(function (ok) {
      if (!ok) return;
      HubApi.postJson('admin/playlists/api/' + id + '/delete').then(function (res) {
        if (!res.success) throw new Error(res.error);
        notyf.success(res.message);
        load();
      }).catch(function (err) { notyf.error(err.message); });
    });
  }

  $('pl-add').addEventListener('click', function () {
    $('pl-name').value = '';
    $('pl-name').classList.remove('is-invalid');
    modal.show();
    setTimeout(function () { $('pl-name').focus(); }, 300);
  });
  $('pl-form').addEventListener('submit', create);
  $('pl-search').addEventListener('input', render);
  $('pl-reload').addEventListener('click', load);
  $('pl-tbody').addEventListener('click', function (e) {
    var b = e.target.closest('[data-act]');
    if (!b) return;
    var id = parseInt(b.getAttribute('data-id'), 10);
    var act = b.getAttribute('data-act');
    if (act === 'edit') window.location.href = HubApi.url('admin/playlists/' + id);
    else if (act === 'preview') window.open(S.playerUrl('playlist', id, true), '_blank', 'noopener');
    else if (act === 'duplicate') duplicate(id);
    else if (act === 'delete') remove(id);
  });

  load();
})();
