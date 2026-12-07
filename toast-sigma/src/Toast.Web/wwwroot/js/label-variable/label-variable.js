/**
 * Biến tem - /admin/label-variable (LabelVariablesController / LabelVariableService, ghi thẳng Configs/label-variables.json)
 * Danh sách lọc phía client (tải 1 lần), Thêm / Sửa qua modal, Sửa có màn xác nhận cũ → mới, Xoá qua SweetAlert2.
 * Biến xác định bằng (Dự án, Tên biến); đang khoá thì không sửa / xoá, bấm ổ khoá để mở (không hỏi lại).
 */
(function () {
  'use strict';

  const cfg = window.LabelVariablePage;
  const notyf = new Notyf({ duration: 3000, position: { x: 'right', y: 'top' }, dismissible: true });
  const token = document.querySelector('input[name="__RequestVerificationToken"]').value;
  const KEY = /^[A-Z0-9_]+$/;
  const SHARED = '';
  const SWAL_BUTTONS = { confirmButton: 'btn btn-primary me-2', cancelButton: 'btn btn-label-secondary' };

  const $ = function (id) { return document.getElementById(id); };
  const el = {
    summary: $('lv-summary'), search: $('lv-search'), filterProject: $('lv-filter-project'), filterSource: $('lv-filter-source'),
    tbody: $('lv-tbody'), modal: $('lv-modal'), modalTitle: $('lv-modal-title'), form: $('lv-form'), save: $('lv-save'),
    key: $('lv-key'), label: $('lv-label'), project: $('lv-project'), source: $('lv-source'), field: $('lv-field'),
    fieldBlock: $('lv-field-block'), fieldNote: $('lv-field-note'), format: $('lv-format'), formatBlock: $('lv-format-block'),
    formatPreview: $('lv-format-preview'), optional: $('lv-optional')
  };
  const modal = new bootstrap.Modal(el.modal);
  const FORMAT_HINT = el.formatPreview.textContent;
  const state = { rows: [], projects: [], sources: [], editing: null };

  // ===== API =====

  async function api(url, options) {
    const res = await fetch(url, Object.assign({
      headers: {
        'Content-Type': 'application/json',
        'X-Requested-With': 'XMLHttpRequest',
        'RequestVerificationToken': token
      }
    }, options));
    if (res.status === 401) {
      window.location.href = cfg.loginUrl + '?returnUrl=' + encodeURIComponent(window.location.pathname);
      throw new Error('Phiên đăng nhập đã hết hạn.');
    }
    if (!res.ok) throw new Error('Lỗi máy chủ (' + res.status + ').');
    return res.json();
  }

  function post(path, body) { return api(cfg.apiUrl + path, { method: 'POST', body: JSON.stringify(body) }); }

  async function loadList() {
    el.tbody.innerHTML = '<tr><td colspan="7" class="text-center py-5"><div class="spinner-border text-primary" role="status"></div></td></tr>';
    try {
      const res = await api(cfg.apiUrl, { method: 'GET' });
      if (!res.success) throw new Error(res.error);
      state.rows = res.data;
      state.projects = res.projects;
      state.sources = res.sources;
      fillFilters();
      const shared = state.rows.filter(isShared).length;
      el.summary.textContent = state.rows.length + ' biến · ' + shared + ' dùng chung · ' + (state.rows.length - shared) + ' theo dự án · ' + res.file;
      render();
      // Card Thử theo WO (label-variable-test.js) chạy lại với khai báo mới
      document.dispatchEvent(new CustomEvent('labelvariables:loaded', { detail: { sources: res.sources, projects: res.projects } }));
    } catch (err) {
      el.summary.textContent = '';
      el.tbody.innerHTML = '<tr><td colspan="7" class="text-center text-danger py-5">' + esc(err.message) + '</td></tr>';
    }
  }

  // ===== Danh sách =====

  function isShared(r) { return !r.project || !r.project.trim(); }
  function source(key) { return state.sources.find(function (s) { return s.key === key; }); }
  function field(src, key) { return src ? src.fields.find(function (f) { return f.key === key; }) : null; }

  // Dự án trong danh sách + dự án của biến đã có (Công đoạn bị xoá khỏi Cài đặt vẫn lọc được)
  function allProjects() {
    const list = state.projects.slice();
    state.rows.forEach(function (r) {
      if (!isShared(r) && !list.some(function (p) { return same(p, r.project); })) list.push(r.project);
    });
    return list;
  }

  function fillFilters() {
    const project = el.filterProject.value, src = el.filterSource.value;
    el.filterProject.innerHTML = '<option value="*">Tất cả dự án</option><option value="">Dùng chung</option>' +
      allProjects().map(function (p) { return '<option value="' + esc(p) + '">' + esc(p) + '</option>'; }).join('');
    el.filterSource.innerHTML = '<option value="">Tất cả nguồn</option>' +
      state.sources.map(function (s) { return '<option value="' + esc(s.key) + '">' + esc(sourceText(s)) + '</option>'; }).join('');
    el.filterProject.value = project || '*';
    el.filterSource.value = src;
    if (el.filterProject.selectedIndex < 0) el.filterProject.value = '*';
    if (el.filterSource.selectedIndex < 0) el.filterSource.value = '';
  }

  function sourceText(s) { return s.system === s.label ? s.label : s.system + ' · ' + s.label; }

  function filteredRows() {
    const q = el.search.value.trim().toLowerCase();
    const project = el.filterProject.value, src = el.filterSource.value;
    return state.rows.filter(function (r) {
      const f = field(source(r.source), r.field);
      const text = [r.key, r.label, r.project, r.field, f && f.label].join(' ').toLowerCase();
      return (!q || text.includes(q))
        && (project === '*' || (project === SHARED ? isShared(r) : same(r.project, project)))
        && (!src || r.source === src);
    });
  }

  const table = ListTable({
    tbody: el.tbody, info: $('lv-info'), pagination: $('lv-pagination'), pageSize: $('lv-page-size'),
    colspan: 7, emptyText: 'Không có biến nào', rows: filteredRows, rowHtml: rowHtml,
    sortValue: {
      key: function (r) { return r.key.toLowerCase(); },
      project: function (r) { return isShared(r) ? '' : r.project.toLowerCase(); },
      source: function (r) { return r.source; }
    }
  });

  function render(firstPage) { table.render(firstPage); }

  function rowHtml(r) {
    const src = source(r.source), f = field(src, r.field);
    const ref = ' data-project="' + esc(r.project || '') + '" data-key="' + esc(r.key) + '"';
    const lockTitle = r.locked ? 'Đang khoá, bấm để mở khoá' : 'Bấm để khoá (chặn sửa / xoá)';
    const lockedAttr = r.locked ? ' disabled title="Biến đang khoá"' : '';
    const fieldHtml = r.source === 'manual' ? '<span class="text-muted">Nhập tay khi in</span>'
      : (f ? esc(f.label) : '<span class="text-danger">Không hỗ trợ</span>') +
        ' <span class="text-muted small lv-mono">' + esc(r.field || '') + '</span>' +
        (r.format ? '<div class="small text-muted lv-mono">' + esc(r.format) + '</div>' : '');
    return '<tr>' +
      '<td class="fw-medium text-heading lv-mono">' + (r.locked ? '<i class="icon-base ti tabler-lock text-warning me-1" title="Đang khoá"></i>' : '') +
        '{' + esc(r.key) + '}</td>' +
      '<td>' + (esc(r.label) || '<span class="text-muted">—</span>') + '</td>' +
      '<td>' + (isShared(r) ? '<span class="badge bg-label-secondary">Dùng chung</span>' : '<span class="badge bg-label-primary">' + esc(r.project) + '</span>') + '</td>' +
      '<td>' + (src ? esc(sourceText(src)) : '<span class="text-danger">' + esc(r.source) + '</span>') + '</td>' +
      '<td>' + fieldHtml + '</td>' +
      '<td>' + (r.optional ? '<span class="badge bg-label-info">Được trống</span>' : '') + '</td>' +
      '<td><div class="d-flex gap-1">' +
        '<button type="button" class="btn btn-sm btn-icon ' + (r.locked ? 'btn-warning' : 'btn-label-warning') + '" data-action="lock"' + ref + ' aria-label="' + lockTitle + '" title="' + lockTitle + '"><i class="icon-base ti ' + (r.locked ? 'tabler-lock' : 'tabler-lock-open') + '"></i></button>' +
        '<button type="button" class="btn btn-sm btn-icon btn-label-primary" data-action="edit"' + ref + ' aria-label="Sửa"' + (r.locked ? lockedAttr : ' title="Sửa"') + '><i class="icon-base ti tabler-edit"></i></button>' +
        '<button type="button" class="btn btn-sm btn-icon btn-label-danger" data-action="delete"' + ref + ' aria-label="Xoá"' + (r.locked ? lockedAttr : ' title="Xoá"') + '><i class="icon-base ti tabler-trash"></i></button>' +
      '</div></td>' +
      '</tr>';
  }

  function find(project, key) {
    return state.rows.find(function (r) { return same(r.key, key) && same(r.project || '', project || ''); });
  }

  // ===== Thêm / Sửa =====

  function fillProjects(current) {
    const list = state.projects.slice();
    if (current && !list.some(function (p) { return same(p, current); })) list.push(current);
    el.project.innerHTML = '<option value="">Dùng chung (mọi dự án)</option>' + list.map(function (p) {
      const missing = !state.projects.some(function (x) { return same(x, p); });
      return '<option value="' + esc(p) + '">' + esc(p) + (missing ? ' (không còn trong Công đoạn)' : '') + '</option>';
    }).join('');
    el.project.value = current || '';
  }

  function fillSources(current) {
    const systems = [];
    state.sources.forEach(function (s) { if (systems.indexOf(s.system) < 0) systems.push(s.system); });
    el.source.innerHTML = '<option value="">Chọn nguồn</option>' + systems.map(function (sys) {
      return '<optgroup label="' + esc(sys) + '">' + state.sources.filter(function (s) { return s.system === sys; }).map(function (s) {
        return '<option value="' + esc(s.key) + '">' + esc(s.label) + '</option>';
      }).join('') + '</optgroup>';
    }).join('');
    el.source.value = current || '';
  }

  // Đổi nguồn: danh sách trường theo nguồn, nhập tay thì ẩn trường; ngày giờ thì hiện Định dạng
  function onSourceChange(fieldValue) {
    const src = source(el.source.value);
    const fields = src ? src.fields : [];
    el.fieldBlock.classList.toggle('d-none', !src || fields.length === 0);
    el.field.innerHTML = '<option value="">Chọn trường</option>' + fields.map(function (f) {
      return '<option value="' + esc(f.key) + '">' + esc(f.label) + ' (' + esc(f.key) + ')</option>';
    }).join('');
    if (fieldValue && !fields.some(function (f) { return f.key === fieldValue; }))
      el.field.insertAdjacentHTML('beforeend', '<option value="' + esc(fieldValue) + '">' + esc(fieldValue) + ' (không hỗ trợ)</option>');
    el.field.value = fieldValue || '';
    onFieldChange();
  }

  function onFieldChange() {
    const f = field(source(el.source.value), el.field.value);
    el.fieldNote.textContent = f ? f.note : '';
    const dateTime = el.source.value === 'system' && el.field.value === 'now';
    el.formatBlock.classList.toggle('d-none', !dateTime);
    if (dateTime) previewFormat();
  }

  let formatTimer = null;
  function previewFormat() {
    clearTimeout(formatTimer);
    formatTimer = setTimeout(async function () {
      const f = el.format.value.trim();
      try {
        const res = await api(cfg.apiUrl + '/format?f=' + encodeURIComponent(f), { method: 'GET' });
        el.formatPreview.className = 'form-text ' + (res.success ? '' : 'text-danger');
        el.formatPreview.textContent = res.success ? 'Bây giờ in ra: ' + res.value + (f ? '' : ' (mặc định dd/MM/yyyy)') : res.error;
      } catch (err) {
        el.formatPreview.className = 'form-text';
        el.formatPreview.textContent = FORMAT_HINT;
      }
    }, 250);
  }

  function open(row) {
    state.editing = row || null;
    el.form.reset();
    clearInvalid();
    el.modalTitle.textContent = row ? 'Sửa biến {' + row.key + '}' : 'Thêm biến';
    el.key.value = row ? row.key : '';
    el.label.value = row ? row.label || '' : '';
    fillProjects(row ? row.project : '');
    fillSources(row ? row.source : '');
    onSourceChange(row ? row.field : '');
    el.format.value = row ? row.format || '' : '';
    if (row) onFieldChange();
    el.optional.checked = !!(row && row.optional);
    modal.show();
    setTimeout(function () { (row ? el.label : el.key).focus(); }, 300);
  }

  function formValue() {
    const src = source(el.source.value);
    const dateTime = el.source.value === 'system' && el.field.value === 'now';
    return {
      key: el.key.value.trim().toUpperCase(),
      label: el.label.value.trim(),
      project: el.project.value || null,
      source: el.source.value,
      field: src && src.fields.length ? el.field.value || null : null,
      format: dateTime ? el.format.value.trim() || null : null,
      optional: el.optional.checked
    };
  }

  // Các mục đổi khi sửa: [nhãn, cũ, mới]
  function changes(before, after) {
    const text = {
      key: function (v) { return v.key ? '{' + v.key + '}' : ''; },
      label: function (v) { return v.label || ''; },
      project: function (v) { return v.project ? v.project : 'Dùng chung'; },
      source: function (v) { const s = source(v.source); return s ? sourceText(s) : v.source; },
      field: function (v) { const f = field(source(v.source), v.field); return v.field ? (f ? f.label + ' (' + v.field + ')' : v.field) : ''; },
      format: function (v) { return v.format || ''; },
      optional: function (v) { return v.optional ? 'Có' : 'Không'; }
    };
    const names = { key: 'Tên biến', label: 'Nhãn', project: 'Dự án', source: 'Nguồn', field: 'Trường', format: 'Định dạng', optional: 'Được trống' };
    return Object.keys(text).filter(function (k) { return text[k](before) !== text[k](after); })
      .map(function (k) { return [names[k], text[k](before), text[k](after)]; });
  }

  async function save(e) {
    e.preventDefault();
    const v = formValue();
    const src = source(v.source);
    const invalid = [
      [el.key, !KEY.test(v.key)],
      [el.source, !src],
      [el.field, !!src && src.fields.length > 0 && !v.field]
    ];
    invalid.forEach(function (m) { m[0].classList.toggle('is-invalid', m[1]); });
    if (invalid.some(function (m) { return m[1]; })) {
      notyf.error(!KEY.test(v.key) && v.key ? 'Tên biến chỉ gồm chữ A-Z, số và dấu _' : 'Vui lòng nhập đủ các trường bắt buộc');
      return;
    }

    const original = state.editing;
    if (original) {
      const diff = changes(original, v);
      if (diff.length === 0) { modal.hide(); notyf.success('Không có thay đổi.'); return; }
      const ok = await Swal.fire({
        title: 'Lưu thay đổi biến {' + original.key + '}?',
        html: '<table class="lv-diff"><thead><tr><th>Mục</th><th>Cũ</th><th>Mới</th></tr></thead><tbody>' +
          diff.map(function (d) {
            return '<tr><td>' + esc(d[0]) + '</td><td class="lv-old">' + (esc(d[1]) || '—') + '</td><td class="lv-new">' + (esc(d[2]) || '—') + '</td></tr>';
          }).join('') + '</tbody></table>' +
          '<div class="small text-muted mt-3">Có hiệu lực ngay với mọi mẫu tem dùng biến này (trạm đang mở phải tải lại).</div>',
        icon: 'question',
        showCancelButton: true,
        confirmButtonText: 'Lưu',
        cancelButtonText: 'Huỷ',
        buttonsStyling: false,
        customClass: SWAL_BUTTONS
      });
      if (!ok.isConfirmed) return;
    }

    setBusy(el.save, true, 'Đang lưu...');
    try {
      const res = await post('/save', { original: original ? { project: original.project || null, key: original.key } : null, variable: v });
      if (!res.success) throw new Error(res.error);
      modal.hide();
      notyf.success(res.message);
      await loadList();
    } catch (err) {
      notyf.error(err.message);
    } finally {
      setBusy(el.save, false, '<i class="icon-base ti tabler-device-floppy me-1"></i>Lưu');
    }
  }

  // ===== Xoá / Khoá =====

  async function confirmDelete(r) {
    if (r.locked) { notyf.error('Biến đang khoá. Mở khoá trước khi xoá.'); return; }
    const result = await Swal.fire({
      title: 'Xoá biến?',
      html: 'Biến <strong class="lv-mono">{' + esc(r.key) + '}</strong> (' + (isShared(r) ? 'dùng chung' : 'dự án ' + esc(r.project)) + ') sẽ bị xoá.<br>' +
        '<span class="small text-muted">Mẫu tem đang dùng biến này sẽ ' + (isShared(r) ? 'thiếu nguồn (phải nhập tay)' : 'dùng biến dùng chung cùng tên nếu có') + '.</span>',
      icon: 'warning',
      showCancelButton: true,
      confirmButtonText: 'Xoá',
      cancelButtonText: 'Huỷ',
      focusCancel: true,
      buttonsStyling: false,
      customClass: { confirmButton: 'btn btn-danger me-2', cancelButton: 'btn btn-label-secondary' }
    });
    if (!result.isConfirmed) return;
    try {
      const res = await post('/delete', { project: r.project || null, key: r.key });
      if (!res.success) throw new Error(res.error);
      notyf.success(res.message);
      await loadList();
    } catch (err) {
      notyf.error(err.message);
    }
  }

  async function toggleLock(r) {
    try {
      const res = await post('/lock', { project: r.project || null, key: r.key, locked: !r.locked });
      if (!res.success) throw new Error(res.error);
      notyf.success(res.message);
      await loadList();
    } catch (err) {
      notyf.error(err.message);
    }
  }

  // ===== Tiện ích =====

  function same(a, b) { return String(a || '').trim().toLowerCase() === String(b || '').trim().toLowerCase(); }

  function clearInvalid() {
    el.form.querySelectorAll('.is-invalid').forEach(function (x) { x.classList.remove('is-invalid'); });
  }

  function setBusy(btn, busy, html) {
    btn.disabled = busy;
    btn.innerHTML = busy ? '<span class="spinner-border spinner-border-sm me-1"></span>' + html : html;
  }

  function esc(s) {
    return String(s == null ? '' : s)
      .replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;')
      .replace(/"/g, '&quot;').replace(/'/g, '&#39;');
  }

  // ===== Sự kiện =====

  el.search.addEventListener('input', function () { render(true); });
  el.filterProject.addEventListener('change', function () { render(true); });
  el.filterSource.addEventListener('change', function () { render(true); });
  $('lv-add').addEventListener('click', function () { open(null); });
  $('lv-reload').addEventListener('click', function () {
    el.search.value = '';
    el.filterProject.value = '*';
    el.filterSource.value = '';
    table.reset();
    loadList();
  });
  el.tbody.addEventListener('click', function (e) {
    const btn = e.target.closest('button[data-action]');
    if (!btn) return;
    const r = find(btn.dataset.project, btn.dataset.key);
    if (!r) return;
    if (btn.dataset.action === 'edit') open(r);
    else if (btn.dataset.action === 'delete') confirmDelete(r);
    else if (btn.dataset.action === 'lock') toggleLock(r);
  });
  // Bấm 1 lần vào dòng = Sửa (biến đang khoá: nút Sửa bị khoá nên không mở)
  window.ToastRowClick.button(el.tbody, '[data-action="edit"]');
  el.key.addEventListener('input', function () {
    const pos = el.key.selectionStart;
    el.key.value = el.key.value.toUpperCase().replace(/[^A-Z0-9_]/g, '_');
    el.key.setSelectionRange(pos, pos);
  });
  el.source.addEventListener('change', function () { onSourceChange(''); });
  el.field.addEventListener('change', onFieldChange);
  el.format.addEventListener('input', previewFormat);
  el.form.addEventListener('input', function (e) { e.target.classList.remove('is-invalid'); });
  el.form.addEventListener('change', function (e) { e.target.classList.remove('is-invalid'); });
  el.form.addEventListener('submit', save);

  loadList();
})();
