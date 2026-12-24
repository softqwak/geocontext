/* Самостоятельный сценарий встроенного интерфейса: тема и обмен утверждения входа. */
(() => {
    'use strict';

    const root = document.documentElement;
    const themeButton = document.getElementById('theme');
    if (themeButton) {
        themeButton.addEventListener('click', () => {
            const dark = root.dataset.theme ? root.dataset.theme === 'dark'
                : matchMedia('(prefers-color-scheme: dark)').matches;
            const next = dark ? 'light' : 'dark';
            root.dataset.theme = next;
            try { localStorage.setItem('geocontext.theme', next); } catch { /* приватный режим */ }
        });
    }

    document.querySelectorAll('[data-copy]').forEach(button => {
        button.addEventListener('click', async () => {
            const value = button.getAttribute('data-copy') || '';
            let ok = false;
            try {
                if (navigator.clipboard && navigator.clipboard.writeText) {
                    await navigator.clipboard.writeText(value);
                    ok = true;
                }
            } catch { /* запасной способ ниже */ }
            if (!ok) {
                try {
                    const area = document.createElement('textarea');
                    area.value = value;
                    area.setAttribute('readonly', '');
                    area.style.position = 'fixed';
                    area.style.opacity = '0';
                    document.body.appendChild(area);
                    area.select();
                    ok = document.execCommand('copy');
                    area.remove();
                } catch { ok = false; }
            }
            if (!ok) return;
            const label = button.textContent;
            button.textContent = 'Скопировано';
            setTimeout(() => { button.textContent = label; }, 1500);
        });
    });

    const callback = document.querySelector('[data-callback]');
    if (callback) {
        const state = new URLSearchParams(location.search).get('state');
        const hash = location.hash || '';
        const valid = hash.startsWith('#a=');
        if (hash) history.replaceState(null, '', '/auth/callback' + location.search);
        const heading = document.getElementById('callback');
        const error = document.getElementById('callback-error');
        const fail = message => {
            if (heading) heading.textContent = 'Не удалось подтвердить вход';
            if (error) {
                error.hidden = false;
                error.textContent = message;
            }
        };
        const decode = value => {
            let raw = value.replace(/-/g, '+').replace(/_/g, '/');
            while (raw.length % 4) raw += '=';
            const binary = atob(raw);
            const bytes = Uint8Array.from(binary, char => char.charCodeAt(0));
            return new TextDecoder().decode(bytes);
        };
        (async () => {
            try {
                if (!valid || !state) throw new Error('missing');
                const assertion = JSON.parse(decode(hash.slice(3)));
                const response = await fetch('/api/geocontext/viewer/session', {
                    method: 'POST',
                    credentials: 'same-origin',
                    headers: { 'Content-Type': 'application/json' },
                    body: JSON.stringify({ state, assertion })
                });
                if (!response.ok) throw new Error('rejected');
                location.replace('/');
            } catch {
                fail('Проверьте адрес агента, срок действия ссылки и повторите вход.');
            }
        })();
    }
})();
