// Drobnosti, které C# v prohlížeči sám neumí: úložiště, signál, návrat do appky, chvění.
window.dz = (function () {
    var PREFIX = 'dz:';
    var appRef = null;
    var updateWaiting = false;

    function safe(fn, fallback) {
        try { return fn(); } catch (e) { return fallback; }
    }

    return {
        // ---- obrázek ke sdílení (ročenka): řádky [text, styl 0 nadpis / 1 karta / 2 text / 3 patička] → PNG ----
        // vrací "shared" | "downloaded" | "" (nepovedlo se → C# pošle text)
        shareImage: async function (lines, fileName, title) {
            try {
                try { await Promise.all([document.fonts.load('44px Caveat'), document.fonts.load('56px CaveatBold')]); } catch (e) { }
                var W = 1080, PAD = 70, maxW = W - 2 * PAD;
                var st = {
                    0: { f: '78px CaveatBold, Caveat, cursive', c: '#1E1E2A', gap: 40, center: true },
                    1: { f: '56px CaveatBold, Caveat, cursive', c: '#6B3E1E', gap: 36 },
                    2: { f: '44px Caveat, cursive', c: '#1E1E2A', gap: 10 },
                    3: { f: '34px Caveat, cursive', c: '#8A8A7A', gap: 40, center: true }
                };
                var cv = document.createElement('canvas'), g = cv.getContext('2d');
                // zalomení slov
                var rows = [];
                lines.forEach(function (l) {
                    var s = st[l[1]] || st[2]; g.font = s.f;
                    var size = parseInt(s.f, 10), words = String(l[0] || ' ').split(' '), cur = '';
                    var out = [];
                    words.forEach(function (w) {
                        var t = cur ? cur + ' ' + w : w;
                        if (g.measureText(t).width > maxW && cur) { out.push(cur); cur = w; } else cur = t;
                    });
                    out.push(cur);
                    var top = (l[1] === 1 && rows.length > 1) ? 34 : 0;   // mezera před další kartou
                    out.forEach(function (t, i) { rows.push({ t: t, s: s, h: size * 1.25, gap: i === out.length - 1 ? s.gap : 0, top: i === 0 ? top : 0 }); });
                });
                var H = PAD * 2 + rows.reduce(function (a, r) { return a + r.top + r.h + r.gap; }, 0);
                cv.width = W; cv.height = Math.ceil(H);
                g = cv.getContext('2d');
                g.fillStyle = '#3B2314'; g.fillRect(0, 0, W, cv.height);
                g.fillStyle = '#F5F5DC';
                if (g.roundRect) { g.beginPath(); g.roundRect(24, 24, W - 48, cv.height - 48, 18); g.fill(); } else g.fillRect(24, 24, W - 48, cv.height - 48);
                var y = PAD;
                g.textBaseline = 'top';
                rows.forEach(function (r) {
                    y += r.top;
                    g.font = r.s.f; g.fillStyle = r.s.c;
                    g.textAlign = r.s.center ? 'center' : 'left';
                    g.fillText(r.t, r.s.center ? W / 2 : PAD, y);
                    y += r.h + r.gap;
                });
                var blob = await new Promise(function (res) { cv.toBlob(res, 'image/png'); });
                if (!blob) return '';
                var file = new File([blob], fileName, { type: 'image/png' });
                if (navigator.canShare && navigator.canShare({ files: [file] })) {
                    try { await navigator.share({ files: [file], title: title }); return 'shared'; }
                    catch (e) { if (e && e.name === 'AbortError') return 'shared'; }
                }
                var a = document.createElement('a');
                a.href = URL.createObjectURL(blob); a.download = fileName;
                document.body.appendChild(a); a.click(); a.remove();
                setTimeout(function () { URL.revokeObjectURL(a.href); }, 5000);
                return 'downloaded';
            } catch (e) { return ''; }
        },

        // ---- krátký zvuk (připíjení); prohlížeč ho pustí jen po ťuknutí uživatele ----
        playSound: function (name) {
            safe(function () {
                var a = new Audio('sounds/' + name + '.mp3');
                var p = a.play();
                if (p && p.catch) p.catch(function () { });
            });
        },

        // ---- sdílení odkazu (akce): systémové sdílení, jinak schránka. Vrací "shared" | "copied" | "" ----
        share: async function (title, text, url) {
            try {
                var data = { title: title, text: text };
                if (url) data.url = url;
                if (navigator.share) { await navigator.share(data); return 'shared'; }
            } catch (e) { if (e && e.name === 'AbortError') return ''; }
            try { await navigator.clipboard.writeText(url ? text + ' ' + url : text); return 'copied'; } catch (e) { return ''; }
        },
        // ---- úložiště (Preferences v appce) ----
        storageAll: function () {
            return safe(function () {
                var out = {};
                for (var i = 0; i < localStorage.length; i++) {
                    var k = localStorage.key(i);
                    if (k && k.indexOf(PREFIX) === 0) out[k] = localStorage.getItem(k);
                }
                return out;
            }, {});
        },
        storageSet: function (k, v) {
            safe(function () {
                if (v === null || v === undefined) localStorage.removeItem(k);
                else localStorage.setItem(k, v);
            });
        },
        // ať Safari data webu přidaného na plochu nemaže
        persist: function () {
            safe(function () { if (navigator.storage && navigator.storage.persist) navigator.storage.persist(); });
        },

        // ---- signál a návrat do appky ----
        isOnline: function () { return navigator.onLine !== false; },
        hook: function (ref) {
            appRef = ref;
            window.addEventListener('online', function () { ref.invokeMethodAsync('OnOnline', true); });
            window.addEventListener('offline', function () { ref.invokeMethodAsync('OnOnline', false); });
            document.addEventListener('visibilitychange', function () {
                if (document.visibilityState === 'visible') ref.invokeMethodAsync('OnResume');
            });
            if (updateWaiting) ref.invokeMethodAsync('OnUpdateReady');
            // zprávy od service workeru: přišlo oznámení / ťuk na oznámení
            if ('serviceWorker' in navigator) {
                navigator.serviceWorker.addEventListener('message', function (e) {
                    var m = e.data || {};
                    if (m.dzPush) ref.invokeMethodAsync('OnPush', JSON.stringify(m.dzPush));
                    if (m.dzOpen) ref.invokeMethodAsync('OnOpen', m.dzOpen);
                });
            }
        },
        updateReady: function () {
            updateWaiting = true;
            if (appRef) appRef.invokeMethodAsync('OnUpdateReady');
        },
        // nová verze čeká → přepnout na ni a načíst znovu
        reload: function () {
            var reg = window.dzReg;
            if (reg && reg.waiting) {
                navigator.serviceWorker.addEventListener('controllerchange', function () { location.reload(); });
                reg.waiting.postMessage('skipWaiting');
            } else {
                location.reload();
            }
        },

        // ---- oznámení (web push) ----
        pushSupported: function () {
            return safe(function () {
                return 'serviceWorker' in navigator && 'PushManager' in window && 'Notification' in window;
            }, false);
        },
        pushConfigured: function () {
            var c = window.dzPushConfig || {};
            return !!(c.appId && c.vapidKey);
        },
        pushPermission: function () {
            return safe(function () { return 'Notification' in window ? Notification.permission : 'unsupported'; }, 'unsupported');
        },
        // vrací token, nebo „error:…“ (config / unsupported / denied / default / chyba)
        pushToken: async function (askPermission) {
            try {
                var m = await import('./push.js');
                return await m.getToken(askPermission);
            } catch (e) {
                return 'error:' + (e && e.message ? e.message : e);
            }
        },

        // ---- poloha ----
        geo: function (timeoutMs, maxAgeMs) {
            return new Promise(function (resolve) {
                if (!('geolocation' in navigator)) return resolve(JSON.stringify({ ok: false, error: 'unsupported' }));
                var done = false;
                var finish = function (r) { if (!done) { done = true; resolve(JSON.stringify(r)); } };
                setTimeout(function () { finish({ ok: false, error: 'timeout' }); }, timeoutMs + 1500);
                navigator.geolocation.getCurrentPosition(function (p) {
                    finish({ ok: true, lat: p.coords.latitude, lon: p.coords.longitude, acc: p.coords.accuracy });
                }, function (e) {
                    finish({ ok: false, error: e.code === 1 ? 'denied' : e.code === 3 ? 'timeout' : 'unavailable' });
                }, { enableHighAccuracy: false, timeout: timeoutMs, maximumAge: maxAgeMs });
            });
        },
        baseUri: function () { return document.baseURI; },
        // hry: šířka prvku (přepočet prstu na scénu) a „chycení“ prstu, ať tah neuteče mimo obrázek
        elWidth: function (el) { return safe(function () { return el.getBoundingClientRect().width; }, 360); },
        capture: function (el, pointerId) { safe(function () { el.setPointerCapture(pointerId); }); },
        elLeft: function (el) { return safe(function () { return el.getBoundingClientRect().left; }, 0); },
        elTop: function (el) { return safe(function () { return el.getBoundingClientRect().top; }, 0); },
        // náklon telefonu (číšník): iPhone chce povolení po ťuknutí; vrací true, když senzor jde
        motionStart: async function () {
            try {
                if (typeof DeviceOrientationEvent === 'undefined') return false;
                if (typeof DeviceOrientationEvent.requestPermission === 'function') {
                    var r = await DeviceOrientationEvent.requestPermission();
                    if (r !== 'granted') return false;
                }
                if (!window.dzTiltHooked) {
                    window.dzTiltHooked = true;
                    window.addEventListener('deviceorientation', function (e) {
                        if (e.gamma !== null && e.gamma !== undefined) window.dzTilt = e.gamma;
                    });
                }
                return true;
            } catch (e) { return false; }
        },
        // stupně, kladně = pravý okraj dolů; -999 = nic nepřišlo
        motionTilt: function () { return typeof window.dzTilt === 'number' ? window.dzTilt : -999; },
        // foukání skla: hlasitost z mikrofonu (nic se nenahrává, jen síla zvuku 0–1)
        micStart: async function () {
            try {
                if (window.dzMic) return true;
                var stream = await navigator.mediaDevices.getUserMedia({ audio: { echoCancellation: false, noiseSuppression: false } });
                var ctx = new (window.AudioContext || window.webkitAudioContext)();
                var src = ctx.createMediaStreamSource(stream);
                var an = ctx.createAnalyser();
                an.fftSize = 1024;
                src.connect(an);
                window.dzMic = { ctx: ctx, an: an, stream: stream, buf: new Float32Array(an.fftSize), level: 0 };
                return true;
            } catch (e) { return false; }
        },
        micLevel: function () {
            var m = window.dzMic;
            if (!m) return 0;
            m.an.getFloatTimeDomainData(m.buf);
            var sum = 0;
            for (var i = 0; i < m.buf.length; i++) sum += m.buf[i] * m.buf[i];
            var rms = Math.sqrt(sum / m.buf.length);
            m.level = m.level * 0.6 + Math.min(1, rms * 6) * 0.4;
            return m.level;
        },
        micStop: function () {
            var m = window.dzMic;
            if (!m) return;
            safe(function () { m.stream.getTracks().forEach(function (t) { t.stop(); }); });
            safe(function () { m.ctx.close(); });
            window.dzMic = null;
        },
        openUrl: function (url) { safe(function () { window.open(url, '_blank', 'noopener'); }); },

        // ---- drobnosti ----
        vibrate: function (ms) { safe(function () { if (navigator.vibrate) navigator.vibrate(ms); }); },
        isStandalone: function () {
            return safe(function () {
                return window.matchMedia('(display-mode: standalone)').matches || window.navigator.standalone === true;
            }, false);
        },
        isIos: function () {
            return /iPad|iPhone|iPod/.test(navigator.userAgent) ||
                (navigator.platform === 'MacIntel' && navigator.maxTouchPoints > 1);
        },
        scrollTop: function () { safe(function () { window.scrollTo(0, 0); }); }
    };
})();
