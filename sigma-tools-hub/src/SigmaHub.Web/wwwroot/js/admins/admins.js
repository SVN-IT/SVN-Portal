// Admin management (/admin/accounts, ADR-004, D12): list (super admins read-only), add with Viindoo check, reset password,
// delete with the shared confirm dialog. Same look as the tools screen (T-115); every text comes from hubT (ADR-006).
(function () {
  'use strict';

  var $ = function (id) { return document.getElementById(id); };
  var el = {
    summary: $('adm-summary'), tbody: $('adm-tbody'), warning: $('adm-viindoo-warning'),
    addForm: $('adm-add-form'), code: $('adm-code'), codeInfo: $('adm-code-info'), password: $('adm-password'), confirm: $('adm-confirm'), addSave: $('adm-add-save'),
    resetForm: $('adm-reset-form'), resetWho: $('adm-reset-who'), resetPassword: $('adm-reset-password'), resetConfirm: $('adm-reset-confirm'), resetSave: $('adm-reset-save')
  };
  var addModal = new bootstrap.Modal($('adm-add-modal'));
  var resetModal = new bootstrap.Modal($('adm-reset-modal'));
  var CODE_HINT = el.codeInfo.textContent;
  var ADD_HTML = el.addSave.innerHTML;
  var RESET_HTML = el.resetSave.innerHTML;
  var state = { rows: [], resetId: null };

  function load() {
    el.tbody.innerHTML = '<tr><td colspan="5" class="text-center py-5"><div class="spinner-border text-primary" role="status"></div></td></tr>';
    return HubApi.getJson('admin/accounts/api').then(function (res) {
      if (!res.success) throw new Error(res.error);
      state.rows = res.data;
      el.warning.classList.toggle('d-none', res.viindooAvailable !== false);
      el.summary.textContent = hubT('Js.Admins.Summary', state.rows.length);
      el.tbody.innerHTML = state.rows.map(rowHtml).join('');
    }).catch(function (err) {
      el.summary.textContent = '';
      el.tbody.innerHTML = '<tr><td colspan="5" class="text-center text-danger py-5">' + esc(err.message) + '</td></tr>';
    });
  }

  function rowHtml(r) {
    var type = r.isSuper
      ? '<span class="badge bg-label-primary">' + esc(hubT('Js.Admins.Super')) + '</span>'
      : '<span class="badge bg-label-secondary">' + esc(hubT('Js.Admins.Db')) + '</span>';
    if (r.isSelf) type += ' <span class="badge bg-label-info">' + esc(hubT('Js.Admins.You')) + '</span>';
    // D11 / AC-40: DB admin no longer active on Viindoo (null = Viindoo unreadable, no mark)
    if (r.orphan === true) type += ' <span class="badge bg-label-danger" data-flag="orphan">' + esc(hubT('Js.Access.Gone')) + '</span>';
    var created = r.createdAt ? esc(formatDate(r.createdAt)) + (r.createdBy ? '<div class="text-body-secondary">' + esc(r.createdBy) + '</div>' : '') : '—';
    var actions = '';
    if (r.canResetPassword) actions += actionButton('reset', r.id, 'btn-label-warning', 'tabler-key', hubT('Js.Admins.ResetPassword'));
    if (r.canDelete) actions += actionButton('delete', r.id, 'btn-label-danger', 'tabler-trash', hubT('Js.Common.Delete'));
    return '<tr data-code="' + esc(r.employeeCode) + '">'
      + '<td class="fw-medium text-heading">' + esc(r.employeeCode) + '</td>'
      + '<td>' + esc(r.name) + '</td>'
      + '<td>' + type + '</td>'
      + '<td class="small">' + created + '</td>'
      + '<td><div class="d-flex gap-1">' + actions + '</div></td></tr>';
  }

  function actionButton(action, id, tone, icon, label) {
    return '<button type="button" class="btn btn-sm btn-icon ' + tone + '" data-action="' + action + '" data-id="' + id + '"'
      + ' title="' + esc(label) + '" aria-label="' + esc(label) + '"><i class="icon-base ti ' + icon + '"></i></button>';
  }

  // ---- add ---------------------------------------------------------------------------------------------------------

  function openAdd() {
    el.addForm.reset();
    clearInvalid(el.addForm);
    el.codeInfo.textContent = CODE_HINT;
    el.codeInfo.className = 'form-text';
    addModal.show();
    setTimeout(function () { el.code.focus(); }, 300);
  }

  // Shows the Viindoo name as soon as 4 digits are typed (the server checks again on save, AC-33)
  var lookupSeq = 0;
  function lookup() {
    var digits = el.code.value.trim();
    if (!/^\d{4}$/.test(digits)) { el.codeInfo.textContent = CODE_HINT; el.codeInfo.className = 'form-text'; return; }
    var seq = ++lookupSeq;
    HubApi.getJson('admin/viindoo/employees/SVN' + digits).then(function (res) {
      if (seq !== lookupSeq) return;
      el.codeInfo.textContent = res.success ? res.data.name : res.error;
      el.codeInfo.className = 'form-text ' + (res.success ? 'text-success' : 'text-danger');
    }).catch(function () { });
  }

  function add(e) {
    e.preventDefault();
    clearInvalid(el.addForm);
    var bad = [
      [el.code, !/^\d{4}$/.test(el.code.value.trim())],
      [el.password, el.password.value.length < parseInt(el.password.getAttribute('minlength'), 10)],
      [el.confirm, el.confirm.value !== el.password.value]
    ];
    bad.forEach(function (m) { m[0].classList.toggle('is-invalid', m[1]); });
    if (bad.some(function (m) { return m[1]; })) return;
    busy(el.addSave, true);
    HubApi.postJson('admin/accounts/api', { employeeCode: 'SVN' + el.code.value.trim(), password: el.password.value }).then(function (res) {
      if (!res.success) throw new Error(res.error);
      addModal.hide();
      notyf.success(res.message);
      return load();
    }).catch(function (err) { notyf.error(err.message); })
      .then(function () { busy(el.addSave, false, ADD_HTML); });
  }

  // ---- reset password / delete -------------------------------------------------------------------------------------

  function openReset(id) {
    var r = state.rows.find(function (x) { return x.id === id; });
    if (!r) return;
    state.resetId = id;
    el.resetForm.reset();
    clearInvalid(el.resetForm);
    el.resetWho.textContent = hubT('Js.Admins.ResetFor', r.employeeCode, r.name);
    resetModal.show();
    setTimeout(function () { el.resetPassword.focus(); }, 300);
  }

  function reset(e) {
    e.preventDefault();
    clearInvalid(el.resetForm);
    var bad = [
      [el.resetPassword, el.resetPassword.value.length < parseInt(el.resetPassword.getAttribute('minlength'), 10)],
      [el.resetConfirm, el.resetConfirm.value !== el.resetPassword.value]
    ];
    bad.forEach(function (m) { m[0].classList.toggle('is-invalid', m[1]); });
    if (bad.some(function (m) { return m[1]; })) return;
    busy(el.resetSave, true);
    HubApi.postJson('admin/accounts/api/' + state.resetId + '/password', { password: el.resetPassword.value }).then(function (res) {
      if (!res.success) throw new Error(res.error);
      resetModal.hide();
      notyf.success(res.message);
    }).catch(function (err) { notyf.error(err.message); })
      .then(function () { busy(el.resetSave, false, RESET_HTML); });
  }

  function confirmDelete(id) {
    var r = state.rows.find(function (x) { return x.id === id; });
    if (!r) return;
    HubConfirm.danger({
      title: hubT('Js.Admins.DeleteTitle'),
      html: hubT('Js.Admins.DeleteBody', '<strong>' + esc(r.employeeCode) + '</strong> · ' + esc(r.name)),
      confirmText: hubT('Js.Common.Delete')
    }).then(function (ok) {
      if (!ok) return null;
      return HubApi.postJson('admin/accounts/api/' + id + '/delete').then(function (res) {
        if (!res.success) throw new Error(res.error);
        notyf.success(res.message);
        return load();
      });
    }).catch(function (err) { notyf.error(err.message); });
  }

  // ---- helpers -----------------------------------------------------------------------------------------------------

  function busy(btn, on, html) {
    btn.disabled = on;
    btn.innerHTML = on ? '<span class="spinner-border spinner-border-sm me-1"></span>' + esc(hubT('Js.Common.Saving')) : html;
  }

  function clearInvalid(form) {
    form.querySelectorAll('.is-invalid').forEach(function (x) { x.classList.remove('is-invalid'); });
  }

  function formatDate(value) {
    var d = new Date(value);
    if (isNaN(d)) return '—';
    var pad = function (n) { return String(n).padStart(2, '0'); };
    return pad(d.getDate()) + '/' + pad(d.getMonth() + 1) + '/' + d.getFullYear() + ' ' + pad(d.getHours()) + ':' + pad(d.getMinutes());
  }

  function esc(s) {
    return String(s == null ? '' : s)
      .replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;')
      .replace(/"/g, '&quot;').replace(/'/g, '&#39;');
  }

  $('adm-add').addEventListener('click', openAdd);
  $('adm-reload').addEventListener('click', load);
  el.code.addEventListener('input', lookup);
  el.addForm.addEventListener('submit', add);
  el.resetForm.addEventListener('submit', reset);
  [el.addForm, el.resetForm].forEach(function (f) {
    f.addEventListener('input', function (e) { if (e.target.classList) e.target.classList.remove('is-invalid'); });
  });
  el.tbody.addEventListener('click', function (e) {
    var btn = e.target.closest('button[data-action]');
    if (!btn) return;
    var id = parseInt(btn.getAttribute('data-id'), 10);
    if (btn.getAttribute('data-action') === 'reset') openReset(id);
    else confirmDelete(id);
  });

  load();
})();
