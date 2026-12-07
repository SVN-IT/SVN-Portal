// Small helpers shared by the signage admin pages (library, playlists, screens).
(function () {
  'use strict';

  function esc(s) {
    return String(s == null ? '' : s)
      .replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;')
      .replace(/"/g, '&quot;').replace(/'/g, '&#39;');
  }

  // Lower case without Vietnamese accents, for search boxes.
  function fold(s) {
    return String(s || '').normalize('NFD').replace(/[̀-ͯ]/g, '').replace(/đ/g, 'd').replace(/Đ/g, 'D').toLowerCase().trim();
  }

  function bytes(n) {
    if (n == null) return '';
    var units = ['B', 'KB', 'MB', 'GB', 'TB'];
    var i = 0;
    while (n >= 1024 && i < units.length - 1) { n /= 1024; i++; }
    return (i === 0 ? n : n.toFixed(n < 10 ? 1 : 0)) + ' ' + units[i];
  }

  function duration(sec) {
    if (sec == null) return '';
    sec = Math.round(sec);
    var h = Math.floor(sec / 3600), m = Math.floor(sec % 3600 / 60), s = sec % 60;
    var mm = (h && m < 10 ? '0' : '') + m;
    return (h ? h + ':' : '') + mm + ':' + (s < 10 ? '0' : '') + s;
  }

  function dateTime(iso) {
    if (!iso) return '';
    var d = new Date(iso);
    return isNaN(d) ? '' : d.toLocaleString(document.documentElement.lang === 'en' ? 'en-GB' : 'vi-VN',
      { day: '2-digit', month: '2-digit', year: 'numeric', hour: '2-digit', minute: '2-digit' });
  }

  // Link that plays something on the screen player; preview=1 keeps it from becoming this browser's remembered pick.
  function playerUrl(type, id, preview) {
    return HubApi.url('tv?' + type + '=' + id + (preview ? '&preview=1' : ''));
  }

  // Square tinted row button, same look as the tools list (D26).
  function actionButton(act, id, tone, icon, label) {
    return '<button type="button" class="btn btn-icon btn-sm ' + tone + '" data-act="' + act + '" data-id="' + id + '" title="' + esc(label) +
      '" aria-label="' + esc(label) + '"><i class="icon-base ti ' + icon + '"></i></button>';
  }

  window.HubSignage = { esc: esc, fold: fold, bytes: bytes, duration: duration, dateTime: dateTime, playerUrl: playerUrl, actionButton: actionButton };
})();
