// Admin tool list (/admin/tools): list filtered client-side (small table, loaded once), add / edit in a modal,
// delete confirmed with SweetAlert2 (AC-25). Same shape as toast's Printer screen. Server validates everything again.
(function () {
  'use strict';

  var $ = function (id) { return document.getElementById(id); };
  var el = {
    summary: $('tl-summary'), search: $('tl-search'), filter: $('tl-filter'), tbody: $('tl-tbody'),
    modal: $('tl-modal'), title: $('tl-modal-title'), form: $('tl-form'), save: $('tl-save'),
    name: $('tl-name'), nameEn: $('tl-name-en'), url: $('tl-url'), group: $('tl-group'), groupEn: $('tl-group-en'), groups: $('tl-groups'), order: $('tl-order'),
    active: $('tl-active'), colors: $('tl-colors'), icons: $('tl-icons'), iconSearch: $('tl-icon-search'),
    previewIcon: $('tl-preview-icon'), previewName: $('tl-preview-name')
  };
  var modal = new bootstrap.Modal(el.modal);
  var DEFAULT_ICON = 'tabler-apps';
  var DEFAULT_COLOR = 'blue';
  var SAVE_HTML = el.save.innerHTML;
  var state = { rows: [], editingId: null, copyFrom: null, icon: DEFAULT_ICON, color: DEFAULT_COLOR };

  // ---- list ------------------------------------------------------------------------------------------------------

  function load() {
    el.tbody.innerHTML = '<tr><td colspan="8" class="text-center py-5"><div class="spinner-border text-primary" role="status"></div></td></tr>';
    return HubApi.getJson('admin/tools/api').then(function (res) {
      if (!res.success) throw new Error(res.error);
      state.rows = res.data;
      // AC-43: Viindoo unreadable → no "no longer on Viindoo" marks, show a warning instead
      $('tl-viindoo-warning').classList.toggle('d-none', res.viindooAvailable !== false);
      var on = state.rows.filter(function (r) { return r.isActive; }).length;
      el.summary.textContent = hubT('Js.Tools.Summary', state.rows.length, on);
      fillGroups();
      render();
    }).catch(function (err) {
      el.summary.textContent = '';
      el.tbody.innerHTML = '<tr><td colspan="8" class="text-center text-danger py-5">' + esc(err.message) + '</td></tr>';
    });
  }

  function fold(s) {
    return String(s || '').normalize('NFD').replace(/[\u0300-\u036f]/g, '').replace(/đ/g, 'd').replace(/Đ/g, 'D').toLowerCase().trim();
  }

  function render() {
    var q = fold(el.search.value);
    var f = el.filter.value;
    var rows = state.rows.filter(function (r) {
      if (f === '1' && !r.isActive) return false;
      if (f === '0' && r.isActive) return false;
      return q === '' || fold(r.name + ' ' + (r.groupName || '') + ' ' + r.url).indexOf(q) !== -1;
    });
    el.tbody.innerHTML = rows.length
      ? rows.map(rowHtml).join('')
      : '<tr><td colspan="8" class="text-center text-body-secondary py-5">' + esc(state.rows.length ? hubT('Js.Tools.NoMatch') : hubT('Js.Tools.NoTools')) + '</td></tr>';
  }

  function rowHtml(r) {
    var status = (r.isActive
      ? '<span class="badge bg-label-success">' + esc(hubT('Js.Tools.Active')) + '</span>'
      : '<span class="badge bg-label-secondary">' + esc(hubT('Js.Tools.Inactive')) + '</span>')
      + (r.isPublic ? ' <span class="badge bg-label-info">' + esc(hubT('Js.Tools.Public')) + '</span>' : '');
    return '<tr data-id="' + r.id + '">'
      + '<td><span class="hub-tile-icon hub-tile-sm hub-color-' + esc(r.color) + '"><i class="icon-base ti ' + esc(r.icon) + '"></i></span></td>'
      + '<td><span class="fw-medium text-heading">' + esc(r.name) + '</span>' + (r.nameEn ? '<div class="small text-body-secondary" lang="en">' + esc(r.nameEn) + '</div>' : '') + '</td>'
      + '<td>' + (r.groupName ? esc(r.groupName) + (r.groupNameEn ? '<div class="small text-body-secondary" lang="en">' + esc(r.groupNameEn) + '</div>' : '') : '<span class="text-body-secondary">' + esc(hubT('Js.Tools.OtherGroup')) + '</span>') + '</td>'
      + '<td class="text-truncate" style="max-width: 280px;">' + urlCell(r.url) + '</td>'
      + '<td class="text-end">' + r.sortOrder + '</td>'
      + '<td>' + status + '</td>'
      + '<td>' + accessCell(r) + '</td>'
      + '<td><div class="d-flex gap-1">'
      + actionButton('access', r.id, 'btn-label-warning', 'tabler-lock-access', hubT('Js.Tools.Access'))
      + actionButton('edit', r.id, 'btn-label-primary', 'tabler-edit', hubT('Js.Common.Edit'))
      + actionButton('duplicate', r.id, 'btn-label-info', 'tabler-copy', hubT('Js.Tools.Duplicate'))
      + actionButton('delete', r.id, 'btn-label-danger', 'tabler-trash', hubT('Js.Common.Delete'))
      + '</div>'
      + '</td></tr>';
  }

  // Row action button, same look as toast's label-template list: small square tinted button with tooltip + aria-label.
  function actionButton(action, id, tone, icon, label) {
    return '<button type="button" class="btn btn-sm btn-icon ' + tone + '" data-action="' + action + '" data-id="' + id + '"'
      + ' title="' + label + '" aria-label="' + label + '"><i class="icon-base ti ' + icon + '"></i></button>';
  }

  // Only http(s) becomes a link, even if bad data reached the DB directly (review T-107 #3, same rule as the portal).
  function urlCell(u) {
    return /^https?:\/\//i.test(u || '')
      ? '<a href="' + esc(u) + '" target="_blank" rel="noopener noreferrer">' + esc(u) + '</a>'
      : '<span class="text-danger">' + esc(u) + '</span>';
  }

  function fillGroups() {
    var seen = {};
    el.groups.innerHTML = '';
    state.rows.forEach(function (r) {
      var g = (r.groupName || '').trim();
      if (!g || seen[g.toLowerCase()]) return;
      seen[g.toLowerCase()] = true;
      var o = document.createElement('option');
      o.value = g;
      el.groups.appendChild(o);
    });
  }

  // ---- form ------------------------------------------------------------------------------------------------------

  function pickIcon(icon) {
    state.icon = icon;
    Array.prototype.forEach.call(el.icons.querySelectorAll('.hub-icon-pick'), function (b) {
      var on = b.getAttribute('data-icon') === icon;
      b.classList.toggle('is-selected', on);
      b.setAttribute('aria-checked', on ? 'true' : 'false');
    });
    preview();
  }

  function pickColor(color) {
    state.color = color;
    Array.prototype.forEach.call(el.colors.querySelectorAll('.hub-swatch'), function (b) {
      var on = b.getAttribute('data-color') === color;
      b.classList.toggle('is-selected', on);
      b.setAttribute('aria-checked', on ? 'true' : 'false');
    });
    preview();
  }

  function preview() {
    el.previewIcon.className = 'hub-tile-icon hub-color-' + state.color;
    el.previewIcon.innerHTML = '';
    var i = document.createElement('i');
    i.className = 'icon-base ti ' + state.icon;
    el.previewIcon.appendChild(i);
    el.previewName.textContent = el.name.value.trim() || hubT('Js.Tools.PreviewName');
  }

  function fill(t) {
    el.form.querySelectorAll('.is-invalid').forEach(function (x) { x.classList.remove('is-invalid'); });
    el.name.value = t ? t.name : '';
    el.nameEn.value = t && t.nameEn ? t.nameEn : '';
    el.url.value = t ? t.url : '';
    el.group.value = t && t.groupName ? t.groupName : '';
    el.groupEn.value = t && t.groupNameEn ? t.groupNameEn : '';
    el.order.value = t ? t.sortOrder : 0;
    el.active.checked = t ? t.isActive : true;
    el.iconSearch.value = '';
    filterIcons();
    pickIcon(t ? t.icon : DEFAULT_ICON);
    pickColor(t ? t.color : DEFAULT_COLOR);
  }

  function openCreate() {
    state.editingId = null;
    state.copyFrom = null;
    el.title.textContent = hubT('Js.Tools.AddTitle');
    fill(null);
    modal.show();
    setTimeout(function () { el.name.focus(); }, 300);
  }

  function openEdit(id) {
    HubApi.getJson('admin/tools/api/' + id).then(function (res) {
      if (!res.success) throw new Error(res.error);
      state.editingId = id;
      state.copyFrom = null;
      el.title.textContent = hubT('Js.Tools.EditTitle');
      fill(res.data);
      modal.show();
    }).catch(function (err) { notyf.error(err.message); });
  }

  // Duplicate: the add modal prefilled from the source; saving creates a new tool and copies its permissions server-side.
  function openDuplicate(id) {
    HubApi.getJson('admin/tools/api/' + id).then(function (res) {
      if (!res.success) throw new Error(res.error);
      var t = res.data;
      state.editingId = null;
      state.copyFrom = id;
      el.title.textContent = hubT('Js.Tools.DuplicateTitle');
      fill(Object.assign({}, t, {
        name: (t.name + ' ' + hubT('Js.Tools.CopySuffix')).slice(0, el.name.maxLength > 0 ? el.name.maxLength : undefined),
        nameEn: t.nameEn ? (t.nameEn + ' (copy)').slice(0, el.nameEn.maxLength > 0 ? el.nameEn.maxLength : undefined) : null
      }));
      preview();
      modal.show();
      setTimeout(function () { el.name.focus(); el.name.select(); }, 300);
    }).catch(function (err) { notyf.error(err.message); });
  }

  function save(e) {
    e.preventDefault();
    var payload = {
      name: el.name.value.trim(),
      nameEn: el.nameEn.value.trim() || null,
      url: el.url.value.trim(),
      groupName: el.group.value.trim() || null,
      groupNameEn: el.groupEn.value.trim() || null,
      sortOrder: parseInt(el.order.value, 10) || 0,
      isActive: el.active.checked,
      icon: state.icon,
      color: state.color
    };
    var bad = [[el.name, !payload.name], [el.url, !/^https?:\/\/[^\s/]+/i.test(payload.url)], [el.groupEn, !!payload.groupNameEn && !payload.groupName]];
    bad.forEach(function (m) { m[0].classList.toggle('is-invalid', m[1]); });
    if (bad.some(function (m) { return m[1]; })) return;

    el.save.disabled = true;
    el.save.innerHTML = '<span class="spinner-border spinner-border-sm me-1"></span>' + esc(hubT('Js.Common.Saving'));
    var path = state.editingId ? 'admin/tools/api/' + state.editingId
      : 'admin/tools/api' + (state.copyFrom ? '?copyFrom=' + state.copyFrom : '');
    HubApi.postJson(path, payload).then(function (res) {
      if (!res.success) throw new Error(res.error);
      modal.hide();
      notyf.success(res.message);
      return load();
    }).catch(function (err) {
      notyf.error(err.message);
    }).then(function () {
      el.save.disabled = false;
      el.save.innerHTML = SAVE_HTML;
    });
  }

  function confirmDelete(id) {
    var r = state.rows.find(function (x) { return x.id === id; });
    if (!r) return;
    HubConfirm.danger({
      title: hubT('Js.Tools.DeleteTitle'),
      html: hubT('Js.Tools.DeleteBody', '<strong>' + esc(r.name) + '</strong>'),
      confirmText: hubT('Js.Common.Delete')
    }).then(function (ok) {
      if (!ok) return null;
      return HubApi.postJson('admin/tools/api/' + id + '/delete').then(function (res) {
        if (!res.success) throw new Error(res.error);
        notyf.success(res.message);
        return load();
      });
    }).catch(function (err) { notyf.error(err.message); });
  }

  function filterIcons() {
    var q = el.iconSearch.value.trim().toLowerCase();
    Array.prototype.forEach.call(el.icons.querySelectorAll('.hub-icon-pick'), function (b) {
      b.classList.toggle('d-none', q !== '' && b.getAttribute('data-icon').indexOf(q) === -1);
    });
  }

  // ---- permissions (ADR-003, AC-27..32, AC-40..44) ------------------------------------------------------------------

  function accessCell(r) {
    var parts = [];
    if (r.isPublic) parts.push('<span class="badge bg-label-info">' + esc(hubT('Js.Tools.Public')) + '</span>');
    if (r.departmentCount) parts.push('<span class="badge bg-label-primary">' + esc(hubT('Js.Tools.DepartmentCount', r.departmentCount)) + '</span>');
    if (r.employeeCount) parts.push('<span class="badge bg-label-primary">' + esc(hubT('Js.Tools.EmployeeCount', r.employeeCount)) + '</span>');
    // AC-31: not public and nobody assigned (active or not, REQ Q8)
    if (r.unassigned) parts.push('<span class="badge bg-label-warning" data-flag="unassigned">' + esc(hubT('Js.Tools.Unassigned')) + '</span>');
    // D11: some permissions point to codes / departments no longer on Viindoo
    if (r.orphanCount) parts.push('<span class="badge bg-label-danger" data-flag="orphans">' + esc(hubT('Js.Tools.OrphanCount', r.orphanCount)) + '</span>');
    return '<div class="d-flex flex-wrap gap-1">' + parts.join('') + '</div>';
  }

  var ax = {
    modal: new bootstrap.Modal($('tl-access-modal')), form: $('tl-access-form'), title: $('tl-access-title'),
    isPublic: $('tl-access-public'), depts: $('tl-access-depts'), code: $('tl-access-code'), add: $('tl-access-add'),
    codeError: $('tl-access-code-error'), list: $('tl-access-employees'), none: $('tl-access-none'),
    warning: $('tl-access-viindoo'), save: $('tl-access-save'), saveHtml: $('tl-access-save').innerHTML,
    toolId: null, employees: []
  };
  var $j = window.jQuery;
  $j(ax.depts).select2({ placeholder: hubT('Js.Access.PickDepartments'), width: '100%', dropdownParent: $j('#tl-access-modal'), closeOnSelect: false });

  function openAccess(id) {
    Promise.all([HubApi.getJson('admin/tools/api/' + id + '/access'), HubApi.getJson('admin/viindoo/departments')])
      .then(function (results) {
        var access = results[0], depts = results[1];
        if (!access.success) throw new Error(access.error);
        ax.toolId = id;
        ax.title.textContent = hubT('Js.Access.Title', access.data.name);
        ax.isPublic.checked = access.data.isPublic;
        ax.warning.classList.toggle('d-none', access.viindooAvailable !== false && depts.available !== false);

        // Department options = Viindoo list + stored ones Viindoo no longer has (still removable, AC-42)
        ax.depts.innerHTML = '';
        var stored = access.data.items.filter(function (i) { return i.kind === 'department'; });
        var known = {};
        (depts.data || []).forEach(function (d) {
          known[String(d.id)] = true;
          ax.depts.appendChild(new Option(d.name, String(d.id), false, false));
        });
        stored.forEach(function (i) {
          if (!known[i.value]) ax.depts.appendChild(new Option(i.orphan === true ? hubT('Js.Access.DepartmentGone', i.label) : i.label, i.value, false, false));
        });
        $j(ax.depts).val(stored.map(function (i) { return i.value; })).trigger('change');

        ax.employees = access.data.items.filter(function (i) { return i.kind === 'employee'; })
          .map(function (i) { return { code: i.value, name: i.label, orphan: i.orphan }; });
        renderEmployees();
        ax.code.value = '';
        showCodeError('');
        ax.modal.show();
      })
      .catch(function (err) { notyf.error(err.message); });
  }

  function renderEmployees() {
    ax.list.innerHTML = '';
    ax.employees.forEach(function (e, index) {
      var li = document.createElement('li');
      li.className = 'list-group-item d-flex justify-content-between align-items-center gap-2';
      var text = document.createElement('div');
      var strong = document.createElement('strong');
      strong.textContent = e.code;
      text.appendChild(strong);
      text.appendChild(document.createTextNode(' · ' + e.name));
      if (e.orphan === true) {
        var badge = document.createElement('span');
        badge.className = 'badge bg-label-danger ms-2';
        badge.textContent = hubT('Js.Access.Gone');
        text.appendChild(badge);
      }
      var remove = document.createElement('button');
      remove.type = 'button';
      remove.className = 'btn btn-sm btn-icon btn-text-danger';
      remove.title = hubT('Js.Access.Remove');
      remove.setAttribute('aria-label', hubT('Js.Access.RemoveCode', e.code));
      remove.innerHTML = '<i class="icon-base ti tabler-x"></i>';
      remove.addEventListener('click', function () { ax.employees.splice(index, 1); renderEmployees(); });
      li.appendChild(text);
      li.appendChild(remove);
      ax.list.appendChild(li);
    });
    ax.none.classList.toggle('d-none', ax.employees.length > 0);
  }

  function showCodeError(text) {
    ax.codeError.textContent = text;
    ax.codeError.classList.toggle('d-none', !text);
    ax.code.classList.toggle('is-invalid', !!text);
  }

  // AC-32: the code must exist and be active on Viindoo before it is added (the server checks again on save)
  function addEmployee() {
    var digits = ax.code.value.trim();
    if (!/^\d{4}$/.test(digits)) { showCodeError(hubT('Js.Portal.CodeFormat')); return; }
    var code = 'SVN' + digits;
    if (ax.employees.some(function (e) { return e.code === code; })) { showCodeError(hubT('Js.Access.CodeDuplicate', code)); return; }
    ax.add.disabled = true;
    HubApi.getJson('admin/viindoo/employees/' + code).then(function (res) {
      if (!res.success) { showCodeError(res.error); return; }
      ax.employees.push({ code: res.data.code, name: res.data.name, orphan: false });
      renderEmployees();
      ax.code.value = '';
      showCodeError('');
      ax.code.focus();
    }).catch(function (err) { showCodeError(err.message); })
      .then(function () { ax.add.disabled = false; });
  }

  function saveAccess(e) {
    e.preventDefault();
    var payload = {
      isPublic: ax.isPublic.checked,
      departments: ($j(ax.depts).val() || []).map(function (v) { return parseInt(v, 10); }),
      employees: ax.employees.map(function (x) { return x.code; })
    };
    ax.save.disabled = true;
    ax.save.innerHTML = '<span class="spinner-border spinner-border-sm me-1"></span>' + esc(hubT('Js.Common.Saving'));
    HubApi.postJson('admin/tools/api/' + ax.toolId + '/access', payload).then(function (res) {
      if (!res.success) throw new Error(res.error);
      ax.modal.hide();
      notyf.success(res.message);
      return load();
    }).catch(function (err) { notyf.error(err.message); })
      .then(function () { ax.save.disabled = false; ax.save.innerHTML = ax.saveHtml; });
  }

  ax.add.addEventListener('click', addEmployee);
  ax.code.addEventListener('keydown', function (e) { if (e.key === 'Enter') { e.preventDefault(); addEmployee(); } });
  ax.code.addEventListener('input', function () { showCodeError(''); });
  ax.form.addEventListener('submit', saveAccess);

  // ---- helpers ---------------------------------------------------------------------------------------------------

  function esc(s) {
    return String(s == null ? '' : s)
      .replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;')
      .replace(/"/g, '&quot;').replace(/'/g, '&#39;');
  }

  // ---- events ----------------------------------------------------------------------------------------------------

  el.search.addEventListener('input', render);
  el.filter.addEventListener('change', render);
  $('tl-add').addEventListener('click', openCreate);
  $('tl-reload').addEventListener('click', function () { el.search.value = ''; el.filter.value = ''; load(); });
  el.tbody.addEventListener('click', function (e) {
    var btn = e.target.closest('button[data-action]');
    if (!btn) return;
    var id = parseInt(btn.getAttribute('data-id'), 10);
    var action = btn.getAttribute('data-action');
    if (action === 'edit') openEdit(id);
    else if (action === 'duplicate') openDuplicate(id);
    else if (action === 'access') openAccess(id);
    else confirmDelete(id);
  });
  el.icons.addEventListener('click', function (e) {
    var b = e.target.closest('.hub-icon-pick');
    if (b) pickIcon(b.getAttribute('data-icon'));
  });
  el.colors.addEventListener('click', function (e) {
    var b = e.target.closest('.hub-swatch');
    if (b) pickColor(b.getAttribute('data-color'));
  });
  el.iconSearch.addEventListener('input', filterIcons);
  el.name.addEventListener('input', preview);
  el.form.addEventListener('input', function (e) { if (e.target.classList) e.target.classList.remove('is-invalid'); });
  el.form.addEventListener('submit', save);

  load();
})();
