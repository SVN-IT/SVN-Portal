/**
 * Biến tem - card Thử theo WO (chỉ đọc). API: GET {apiUrl}/test?wo=&templateId=&project=, POST {apiUrl}/preview.
 * Nhập WO -> mẫu tem của sản phẩm (đổi được, hoặc "Không dùng mẫu" + chọn dự án) -> bảng Biến · Định nghĩa dùng · Nguồn · Giá trị.
 * Danh sách biến tải lại (thêm / sửa / xoá / khoá) thì chạy lại lần thử đang xem.
 */
(function () {
  'use strict';

  const cfg = window.LabelVariablePage;
  const token = document.querySelector('input[name="__RequestVerificationToken"]').value;
  const NO_TEMPLATE = '0';
  const $ = function (id) { return document.getElementById(id); };
  const el = {
    form: $('lt-form'), wo: $('lt-wo'), run: $('lt-run'), template: $('lt-template'), project: $('lt-project'),
    previewBtn: $('lt-preview-btn'), result: $('lt-result'), info: $('lt-info'), warnings: $('lt-warnings'), tbody: $('lt-tbody')
  };
  const previewModal = new bootstrap.Modal($('lt-preview-modal'));
  const state = { sources: [], projects: [], wo: '', data: null, busy: false };

  async function api(url, options) {
    const res = await fetch(url, Object.assign({
      headers: { 'Content-Type': 'application/json', 'X-Requested-With': 'XMLHttpRequest', 'RequestVerificationToken': token }
    }, options));
    if (res.status === 401) {
      window.location.href = cfg.loginUrl + '?returnUrl=' + encodeURIComponent(window.location.pathname);
      throw new Error('Phiên đăng nhập đã hết hạn.');
    }
    if (!res.ok) throw new Error('Lỗi máy chủ (' + res.status + ').');
    return res.json();
  }

  const preview = ZplPreview.create('lt-preview', {
    previewUrl: cfg.apiUrl + '/preview',
    request: api,
    getSource: function () {
      const d = state.data || {}, t = d.template || {};
      return {
        zplData: t.zplData || '',
        size: t.size,
        dpmm: t.dpmm,
        variables: (d.rows || []).filter(function (r) { return r.used; }).map(function (r) { return { key: r.key, value: r.value }; }),
        fileName: [d.wo && d.wo.name, t.type].filter(Boolean).join('_').replace(/[^\w.-]+/g, '-') || 'label'
      };
    }
  });

  // templateId: undefined = để server tự chọn (WO mới)
  async function run(templateId) {
    const wo = el.wo.value.trim();
    if (!wo) { el.wo.focus(); return; }
    const params = new URLSearchParams({ wo: wo });
    if (templateId !== undefined) params.set('templateId', templateId);
    if (templateId === NO_TEMPLATE && el.project.value) params.set('project', el.project.value);
    setBusy(true);
    try {
      const res = await api(cfg.apiUrl + '/test?' + params, { method: 'GET' });
      if (!res.success) throw new Error(res.error);
      state.wo = wo;
      state.data = res;
      render();
    } catch (err) {
      state.data = null;
      el.result.classList.remove('d-none');
      el.info.innerHTML = '';
      el.tbody.innerHTML = '';
      el.warnings.innerHTML = alertHtml('danger', [err.message]);
      [el.template, el.project, el.previewBtn].forEach(function (x) { x.classList.add('d-none'); });
    } finally {
      setBusy(false);
    }
  }

  // Chạy lại với lựa chọn đang có (sau khi sửa biến)
  function rerun() {
    if (!state.data || state.busy) return;
    el.wo.value = state.wo;
    run(state.data.template ? String(state.data.template.id) : NO_TEMPLATE);
  }

  function render() {
    const d = state.data;
    el.result.classList.remove('d-none');

    el.template.innerHTML = d.templates.map(function (t) {
      return '<option value="' + t.id + '">Mẫu ' + esc([t.type, t.operation, t.size].filter(Boolean).join(' · ')) + '</option>';
    }).join('') + '<option value="' + NO_TEMPLATE + '">Không dùng mẫu (mọi biến đã khai báo)</option>';
    el.template.value = d.template ? String(d.template.id) : NO_TEMPLATE;
    el.template.classList.remove('d-none');

    el.project.innerHTML = '<option value="">Dự án: dùng chung</option>' +
      state.projects.map(function (p) { return '<option value="' + esc(p) + '">Dự án: ' + esc(p) + '</option>'; }).join('');
    el.project.value = d.template ? '' : (d.project || '');
    el.project.classList.toggle('d-none', !!d.template);
    el.previewBtn.classList.toggle('d-none', !d.template);

    const w = d.wo;
    const stateText = { done: 'đã hoàn thành', cancel: 'đã huỷ' }[w.state];
    el.info.innerHTML = [
      '<span class="fw-medium text-heading lv-mono">' + esc(w.name) + '</span>' +
        (w.requested && !same(w.requested, w.name) ? ' <span class="text-muted">(nhập ' + esc(w.requested) + ')</span>' : '') +
        (stateText ? ' <span class="badge bg-label-secondary">' + stateText + '</span>' : ''),
      esc([w.productCode, w.productName].filter(Boolean).join(' · ')),
      w.saleOrder ? 'Đơn bán ' + esc(w.saleOrder) : '',
      'Dự án: ' + (d.project ? esc(d.project) : 'dùng chung')
    ].filter(Boolean).join(' <span class="text-muted mx-1">|</span> ');

    const missing = d.rows.filter(function (r) { return r.missing; });
    const notes = d.warnings.slice();
    el.warnings.innerHTML =
      (missing.length ? alertHtml('danger', ['Thiếu giá trị: ' + missing.map(function (r) { return '{' + r.key + '}'; }).join(', ') + '.']) : '') +
      (notes.length ? alertHtml('warning', notes) : '') +
      (!missing.length && d.template ? alertHtml('success', ['Đủ giá trị cho mẫu này.']) : '');

    el.tbody.innerHTML = d.rows.length ? d.rows.map(rowHtml).join('')
      : '<tr><td colspan="4" class="text-center text-muted py-4">Không có biến nào</td></tr>';
  }

  function rowHtml(r) {
    const cls = [r.used ? '' : 'lt-unused', r.missing ? 'lt-missing' : ''].filter(Boolean).join(' ');
    const value = r.value
      ? '<span class="lt-value">' + esc(r.value) + '</span>'
      : r.missing ? '<span class="badge bg-danger">THIẾU</span>' : '<span class="text-muted">(trống' + (r.optional ? ', được trống' : '') + ')</span>';
    return '<tr' + (cls ? ' class="' + cls + '"' : '') + '>' +
      '<td><span class="lv-mono">{' + esc(r.key) + '}</span>' + (r.label !== r.key ? '<div class="small text-muted">' + esc(r.label) + '</div>' : '') +
        (r.used ? '' : '<div class="small text-muted">mẫu không dùng</div>') + '</td>' +
      '<td>' + scopeHtml(r) + '</td>' +
      '<td>' + sourceHtml(r) + '</td>' +
      '<td>' + value + '</td>' +
      '</tr>';
  }

  function scopeHtml(r) {
    if (r.scope === 'template') {
      return '<span class="badge bg-label-primary">Lưu trong mẫu</span>' +
        (r.source ? '<div class="small text-muted mt-1">ghi đè biến ' + (r.defProject ? 'của ' + esc(r.defProject) : 'dùng chung') + '</div>' : '');
    }
    if (r.scope === 'project') return '<span class="badge bg-label-info">Dự án ' + esc(r.defProject) + '</span>';
    if (r.scope === 'shared') return '<span class="badge bg-label-secondary">Dùng chung</span>';
    return '<span class="badge bg-label-danger">Chưa khai báo</span>';
  }

  function sourceHtml(r) {
    if (!r.source) return '<span class="text-muted">—</span>';
    const src = state.sources.find(function (s) { return s.key === r.source; });
    const f = src && src.fields.find(function (x) { return x.key === r.field; });
    const name = src ? (src.system === src.label ? src.label : src.system + ' · ' + src.label) : r.source;
    return esc(name) + (f ? '<div class="small text-muted">' + esc(f.label) + ' <span class="lv-mono">(' + esc(f.key) + ')</span>' +
      (r.format ? ' · <span class="lv-mono">' + esc(r.format) + '</span>' : '') + '</div>' : '');
  }

  function alertHtml(type, lines) {
    return '<div class="alert alert-' + type + ' py-2 mb-3">' + lines.map(esc).join('<br>') + '</div>';
  }

  function setBusy(busy) {
    state.busy = busy;
    el.run.disabled = busy;
    el.run.innerHTML = busy
      ? '<span class="spinner-border spinner-border-sm me-1" role="status"></span>Đang thử...'
      : '<i class="icon-base ti tabler-player-play me-1"></i>Thử';
  }

  function same(a, b) { return String(a || '').trim().toLowerCase() === String(b || '').trim().toLowerCase(); }

  function esc(s) {
    return String(s == null ? '' : s)
      .replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;')
      .replace(/"/g, '&quot;').replace(/'/g, '&#39;');
  }

  el.form.addEventListener('submit', function (e) { e.preventDefault(); run(); });
  el.template.addEventListener('change', function () { el.wo.value = state.wo; run(el.template.value); });
  el.project.addEventListener('change', function () { el.wo.value = state.wo; run(NO_TEMPLATE); });
  el.previewBtn.addEventListener('click', function () {
    previewModal.show();
    preview.reset();
    preview.refresh();
  });
  document.addEventListener('labelvariables:loaded', function (e) {
    state.sources = e.detail.sources;
    state.projects = e.detail.projects;
    rerun();
  });
})();
