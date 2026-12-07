/**
 * Cài đặt - /admin/settings (SettingsController / SettingsService): sửa thẳng appsettings.json.
 * Tải 1 lần, sửa ở các tab, 1 nút Lưu gửi tất cả. PIN / mật khẩu không bao giờ tải xuống: ô trống = giữ giá trị cũ.
 * Ca làm việc: kiểm tra + giải thích ở server (POST {apiUrl}/shifts) mỗi lần sửa, trang chỉ hiện (không viết lại quy tắc bằng JS).
 * Mục bị nguồn cấu hình khác đè (appsettings.Production.json, user-secrets, biến môi trường...) hiện cảnh báo vàng: sửa ở đây không có tác dụng.
 */
(function () {
  'use strict';

  const cfg = window.SettingsPage;
  const notyf = new Notyf({ duration: 4000, position: { x: 'right', y: 'top' }, dismissible: true });
  const token = document.querySelector('input[name="__RequestVerificationToken"]').value;
  const $ = function (id) { return document.getElementById(id); };
  const el = {
    file: $('set-file'), save: $('set-save'), reload: $('set-reload'), form: $('set-form'), pinHint: $('set-pin-hint'),
    users: $('set-users'), shifts: $('set-shifts'), shiftCheck: $('set-shift-check'), types: $('set-types'), operations: $('set-operations'), sizes: $('set-sizes'), projects: $('set-projects')
  };
  const LISTS = ['types', 'operations', 'sizes'];
  const state = { data: null, dirty: false, shiftTimer: 0, shiftSeq: 0 };

  async function api(method, body, url) {
    const res = await fetch(url || cfg.apiUrl, {
      method: method,
      headers: { 'X-Requested-With': 'XMLHttpRequest', 'RequestVerificationToken': token, 'Content-Type': 'application/json' },
      body: body ? JSON.stringify(body) : undefined
    });
    if (res.status === 401) {
      window.location.href = cfg.loginUrl + '?returnUrl=' + encodeURIComponent(window.location.pathname);
      throw new Error('Phiên đăng nhập đã hết hạn.');
    }
    if (!res.ok) throw new Error('Lỗi máy chủ (' + res.status + ').');
    return res.json();
  }

  // ===== Tải / vẽ =====

  async function load() {
    el.save.disabled = true;
    el.file.textContent = 'Đang tải...';
    try {
      const res = await api('GET');
      if (!res.success) throw new Error(res.error);
      el.file.textContent = res.file;
      render(res.data, res.overrides);
    } catch (err) {
      el.file.textContent = '';
      notyf.error(err.message);
    }
  }

  function render(data, overrides) {
    state.data = data;
    el.form.querySelectorAll('[data-field]').forEach(function (input) {
      const v = get(data, input.dataset.field);
      if (input.type === 'checkbox') input.checked = !!v;
      else input.value = v == null ? '' : v;
    });
    syncPinField();
    el.users.innerHTML = data.adminUsers.map(userRow).join('');
    el.shifts.innerHTML = (data.station.shifts || []).map(shiftRow).join('');
    initTimes(el.shifts);
    checkShifts();
    LISTS.forEach(function (k) { el[k].innerHTML = (data.labelTemplate[k] || []).map(optionRow).join(''); });
    el.projects.innerHTML = data.projects.map(projectRow).join('');
    el.form.querySelectorAll('.set-override').forEach(function (box) {
      const src = overrides && overrides[box.dataset.key];
      box.innerHTML = src
        ? '<div class="alert alert-warning small py-2 mt-2 mb-2"><i class="icon-base ti tabler-alert-triangle me-1"></i>Đang bị <strong>' + esc(src) +
          '</strong> đè: sửa ở đây không có tác dụng, sửa ở nguồn đó.</div>'
        : '';
    });
    setDirty(false);
  }

  function userRow(u) {
    const me = cfg.currentUser && u.originalUserName && u.originalUserName.toLowerCase() === cfg.currentUser.toLowerCase();
    return '<tr data-original="' + esc(u.originalUserName || '') + '">' +
      '<td><input type="text" class="form-control form-control-sm" data-role="userName" value="' + esc(u.userName) + '" autocomplete="off" />' +
        '</td>' +
      '<td><input type="password" class="form-control form-control-sm" data-role="password" autocomplete="new-password" placeholder="' +
        (u.hasPassword ? 'giữ mật khẩu cũ' : 'nhập mật khẩu') + '" /></td>' +
      '<td class="text-center">' + (me ? '' : removeButton()) + '</td></tr>';
  }

  function shiftRow(x) {
    function time(role, v) {
      return '<td><input type="text" class="form-control form-control-sm" data-role="' + role + '" value="' + esc(v || '') + '" placeholder="HH:mm" autocomplete="off" /></td>';
    }
    return '<tr>' +
      '<td><input type="text" class="form-control form-control-sm" data-role="name" maxlength="20" value="' + esc(x.name) + '" placeholder="VD Ngày" /></td>' +
      time('start', x.start) + time('end', x.end) + time('closeAt', x.closeAt) +
      '<td class="small" data-role="explain"></td>' +
      '<td class="text-center">' + removeButton() + '</td></tr>';
  }

  // Ô giờ ca: chọn giờ dạng 24h (flatpickr), vẫn gõ tay được (server nhận 8h, 8:00, 08.30...). <input type="time"> hiện 12h / 24h theo máy nên không dùng
  function initTimes(root) {
    if (!window.flatpickr) return;
    root.querySelectorAll('[data-role="start"], [data-role="end"], [data-role="closeAt"]').forEach(function (input) {
      if (input._flatpickr) return;
      flatpickr(input, {
        enableTime: true, noCalendar: true, time_24hr: true, dateFormat: 'H:i', allowInput: true, minuteIncrement: 15,
        onChange: function () { scheduleShiftCheck(); setDirty(true); }
      });
    });
  }

  function collectShifts() {
    return rows(el.shifts).map(function (r) {
      return { name: val(r, 'name'), start: val(r, 'start'), end: val(r, 'end'), closeAt: val(r, 'closeAt') || null };
    });
  }

  // Hỏi server kiểm tra ca (gõ liên tục thì chờ 300 ms); kết quả cũ về muộn thì bỏ
  function scheduleShiftCheck() {
    clearTimeout(state.shiftTimer);
    state.shiftTimer = setTimeout(checkShifts, 300);
  }

  async function checkShifts() {
    const seq = ++state.shiftSeq;
    try {
      const res = await api('POST', collectShifts(), cfg.apiUrl + '/shifts');
      if (seq !== state.shiftSeq) return;
      if (!res.success) throw new Error(res.error);
      const c = res.check;
      rows(el.shifts).forEach(function (r, i) { r.querySelector('[data-role="explain"]').textContent = c.explain[i] || ''; });
      el.shiftCheck.innerHTML =
        (c.errors.length ? alertBox('danger', 'Chưa lưu được', c.errors) : '') +
        (c.warnings.length ? alertBox('warning', 'Lưu ý', c.warnings) : '');
    } catch (err) {
      if (seq === state.shiftSeq) el.shiftCheck.innerHTML = alertBox('danger', 'Không kiểm tra được ca', [err.message]);
    }
  }

  function alertBox(type, title, lines) {
    return '<div class="alert alert-' + type + ' small py-2 mb-2"><div class="fw-medium mb-1">' + esc(title) + '</div>' +
      lines.map(function (l) { return '<div>' + esc(l) + '</div>'; }).join('') + '</div>';
  }

  function optionRow(o) {
    return '<tr>' +
      '<td><input type="text" class="form-control form-control-sm" data-role="value" value="' + esc(o.value) + '" /></td>' +
      '<td><input type="text" class="form-control form-control-sm" data-role="description" value="' + esc(o.description || '') + '" /></td>' +
      '<td class="text-center"><input type="checkbox" class="form-check-input" data-role="isDefault"' + (o.isDefault ? ' checked' : '') + ' aria-label="Mặc định" /></td>' +
      '<td class="text-nowrap">' + moveButtons() + removeButton() + '</td></tr>';
  }

  function projectRow(p) {
    return '<tr>' +
      '<td><input type="text" class="form-control form-control-sm" data-role="name" value="' + esc(p.name) + '" /></td>' +
      '<td><input type="text" class="form-control form-control-sm" data-role="customer" value="' + esc(p.customer || '') + '" /></td>' +
      '<td><input type="text" class="form-control form-control-sm" data-role="note" value="' + esc(p.note || '') + '" /></td>' +
      '<td><input type="text" class="form-control form-control-sm" data-role="subTypes" value="' + esc((p.subTypes || []).join(', ')) + '" placeholder="Dock, Case, ..." /></td>' +
      '<td class="text-nowrap">' + moveButtons() + removeButton() + '</td></tr>';
  }

  function moveButtons() {
    return '<button type="button" class="btn btn-sm btn-icon btn-text-secondary" data-action="up" aria-label="Lên" title="Lên"><i class="icon-base ti tabler-arrow-up"></i></button>' +
      '<button type="button" class="btn btn-sm btn-icon btn-text-secondary" data-action="down" aria-label="Xuống" title="Xuống"><i class="icon-base ti tabler-arrow-down"></i></button>';
  }

  function removeButton() {
    return '<button type="button" class="btn btn-sm btn-icon btn-text-danger" data-action="remove" aria-label="Xoá" title="Xoá"><i class="icon-base ti tabler-trash"></i></button>';
  }

  // Tắt "Bắt buộc PIN leader" thì khoá ô PIN (nhìn là biết đang tắt); ô trống = giữ PIN cũ nên không mất PIN đã lưu
  function syncPinField() {
    const pin = $('set-pin'), on = $('set-require-pin').checked;
    pin.disabled = !on;
    if (!on) pin.value = '';
    el.pinHint.textContent = !on ? 'Đang tắt PIN leader: không hỏi PIN. Bật lại để đổi PIN.'
      : state.data.station.hasLeaderPin ? 'Đã có PIN. Để trống = giữ PIN cũ.' : 'Chưa có PIN.';
  }

  // ===== Sửa =====

  function setDirty(dirty) {
    state.dirty = dirty;
    el.save.disabled = !dirty;
  }

  el.form.addEventListener('input', function (e) {
    if (el.shifts.contains(e.target)) scheduleShiftCheck();
    setDirty(true);
  });
  el.form.addEventListener('change', function (e) {
    // Mặc định: mỗi danh sách chỉ 1 giá trị
    if (e.target.dataset.role === 'isDefault' && e.target.checked) {
      e.target.closest('tbody').querySelectorAll('[data-role="isDefault"]').forEach(function (c) { if (c !== e.target) c.checked = false; });
    }
    if (e.target.id === 'set-require-pin') syncPinField();
    setDirty(true);
  });
  el.form.addEventListener('click', function (e) {
    const add = e.target.closest('[data-add]');
    if (add) {
      const k = add.dataset.add;
      const tbody = el[k];
      const html = k === 'users' ? userRow({ userName: '', originalUserName: '', hasPassword: false })
        : k === 'shifts' ? shiftRow({ name: '', start: '', end: '', closeAt: '' })
        : k === 'projects' ? projectRow({ name: '', customer: '', note: '', subTypes: [] })
        : optionRow({ value: '', description: '', isDefault: false });
      tbody.insertAdjacentHTML('beforeend', html);
      if (k === 'shifts') initTimes(tbody.lastElementChild);
      tbody.lastElementChild.querySelector('input').focus();
      if (k === 'shifts') checkShifts();
      setDirty(true);
      return;
    }
    const btn = e.target.closest('[data-action]');
    if (!btn) return;
    const row = btn.closest('tr');
    const inShifts = el.shifts.contains(row);
    if (btn.dataset.action === 'remove') row.remove();
    if (inShifts) checkShifts();
    else if (btn.dataset.action === 'up' && row.previousElementSibling) row.parentNode.insertBefore(row, row.previousElementSibling);
    else if (btn.dataset.action === 'down' && row.nextElementSibling) row.parentNode.insertBefore(row.nextElementSibling, row);
    setDirty(true);
  });

  // ===== Lưu =====

  function collect() {
    const data = { station: {}, testWo: {}, labelTemplate: {} };
    el.form.querySelectorAll('[data-field]').forEach(function (input) {
      let v = input.type === 'checkbox' ? input.checked : input.value;
      if (input.type === 'number') v = input.value === '' ? 0 : Number(input.value);
      set(data, input.dataset.field, v);
    });
    data.station.shifts = collectShifts();
    data.adminUsers = rows(el.users).map(function (r) {
      return { userName: val(r, 'userName'), originalUserName: r.dataset.original || null, password: r.querySelector('[data-role="password"]').value || null };
    });
    LISTS.forEach(function (k) {
      data.labelTemplate[k] = rows(el[k]).map(function (r) {
        return { value: val(r, 'value'), description: val(r, 'description') || null, isDefault: r.querySelector('[data-role="isDefault"]').checked };
      });
    });
    data.projects = rows(el.projects).map(function (r) {
      return {
        name: val(r, 'name'), customer: val(r, 'customer'), note: val(r, 'note') || null,
        subTypes: val(r, 'subTypes').split(',').map(function (s) { return s.trim(); }).filter(Boolean)
      };
    });
    return data;
  }

  async function save() {
    el.save.disabled = true;
    try {
      const res = await api('POST', collect());
      if (!res.success) throw new Error(res.error);
      render(res.data, res.overrides);
      notyf.success(res.changed.length ? 'Đã lưu ' + res.changed.length + ' mục vào appsettings.json.' : 'Không có thay đổi.');
    } catch (err) {
      el.save.disabled = false;
      notyf.open({ type: 'error', message: err.message, duration: 8000 });
    }
  }

  el.save.addEventListener('click', save);
  el.reload.addEventListener('click', load);
  window.addEventListener('beforeunload', function (e) {
    if (state.dirty) { e.preventDefault(); e.returnValue = ''; }
  });

  // ===== Tiện ích =====

  function rows(tbody) { return Array.from(tbody.querySelectorAll('tr')); }
  function val(row, role) { return row.querySelector('[data-role="' + role + '"]').value.trim(); }
  function get(obj, path) { return path.split('.').reduce(function (o, k) { return o == null ? o : o[k]; }, obj); }
  function set(obj, path, v) {
    const parts = path.split('.');
    let o = obj;
    for (let i = 0; i < parts.length - 1; i++) o = o[parts[i]] = o[parts[i]] || {};
    o[parts[parts.length - 1]] = v;
  }
  function esc(s) {
    return String(s == null ? '' : s)
      .replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;')
      .replace(/"/g, '&quot;').replace(/'/g, '&#39;');
  }

  load();
})();
