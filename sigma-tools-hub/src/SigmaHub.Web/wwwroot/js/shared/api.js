// Shared fetch helper (conventions section 4): app-relative URLs from <body data-base>, antiforgery header,
// X-Requested-With so the server answers 401 instead of redirecting. Default 401 handling sends admins to the login page;
// pages with their own meaning of 401 (the portal) pass onUnauthorized.
(function () {
  'use strict';

  // Translated client string (ADR-006): window.HubI18n is rendered by the layout from the "Js.*" resx keys.
  // hubT('Js.Key', a, b) replaces {0}, {1}; a missing key returns the key itself so gaps are visible.
  window.hubT = function (key) {
    var dict = window.HubI18n || {};
    var text = Object.prototype.hasOwnProperty.call(dict, key) ? dict[key] : key;
    var args = Array.prototype.slice.call(arguments, 1);
    return String(text).replace(/\{(\d+)\}/g, function (m, i) { return args[i] === undefined ? m : String(args[i]); });
  };

  function base() {
    return document.body.getAttribute('data-base') || '/';
  }

  function token() {
    var input = document.querySelector('input[name="__RequestVerificationToken"]');
    return input ? input.value : '';
  }

  function url(path) {
    return base() + String(path).replace(/^\//, '');
  }

  function post(path, data, options) {
    options = options || {};
    var body = new URLSearchParams();
    Object.keys(data || {}).forEach(function (k) { body.append(k, data[k]); });
    return fetch(url(path), {
      method: 'POST',
      credentials: 'same-origin',
      headers: {
        'X-Requested-With': 'XMLHttpRequest',
        'RequestVerificationToken': token(),
        'Content-Type': 'application/x-www-form-urlencoded'
      },
      body: body,
      keepalive: !!options.keepalive
    }).then(function (res) {
      if (res.status === 401) {
        if (options.onUnauthorized) options.onUnauthorized(res);
        else window.location.href = url('admin/account/login');
      }
      return res;
    });
  }

  // JSON API (admin screens): { success, data | error }. 401 → login page with returnUrl; other HTTP errors throw.
  function json(method, path, body) {
    return fetch(url(path), {
      method: method,
      credentials: 'same-origin',
      headers: {
        'X-Requested-With': 'XMLHttpRequest',
        'RequestVerificationToken': token(),
        'Content-Type': 'application/json'
      },
      body: body === undefined ? undefined : JSON.stringify(body)
    }).then(function (res) {
      if (res.status === 401) {
        window.location.href = url('admin/account/login') + '?returnUrl=' + encodeURIComponent(window.location.pathname);
        throw new Error(hubT('Js.Api.SessionExpired'));
      }
      if (!res.ok) throw new Error(hubT('Js.Api.ServerError', res.status));
      return res.json();
    });
  }

  function getJson(path) { return json('GET', path); }
  function postJson(path, body) { return json('POST', path, body === undefined ? {} : body); }

  window.HubApi = { base: base, url: url, token: token, post: post, getJson: getJson, postJson: postJson };
})();
