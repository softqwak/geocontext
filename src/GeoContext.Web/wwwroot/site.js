const find = s => document.querySelector(s);
const error = message => find('#error').textContent = message;
async function post(url, body) {
    const response = await fetch(url, {method:'POST', headers:{'Content-Type':'application/json'}, body:JSON.stringify(body)});
    if (!response.ok) throw Error();
    return response;
}
if (find('#login')) {
    const form = find('#login'), custom = find('#custom');
    form.onchange = () => {
        custom.hidden = form.elements.agent.value !== 'other';
        custom.required = !custom.hidden;
    };
    async function start(agent) {
        try {
            const response = await post('/auth/start',{agent});
            const {url} = await response.json();
            sessionStorage.pending = new URL(url).origin;
            sessionStorage.tried = '1';
            location.assign(url);
        } catch { error('Проверьте HTTPS-адрес агента и доступность Геоконтекста.'); }
    }
    form.onsubmit = e => {
        e.preventDefault();
        const value = form.elements.agent.value;
        start(value === 'other' ? custom.value : value);
    };
    // Only automatically visit a built-in demo origin.
    const hint = localStorage.getItem('geoAgent');
    if (!location.search && !sessionStorage.tried && ['https://agent1.localhost','https://agent2.localhost'].includes(hint))
        start(hint);
}
if (find('#callback')) {
    const state = new URLSearchParams(location.search).get('state');
    const data = location.hash.slice(3).replaceAll('-','+').replaceAll('_','/');
    const valid = location.hash.startsWith('#a=');
    history.replaceState(null,'','/auth/callback');
    (async () => {
        try {
            if (!valid) throw Error();
            await post('/api/geocontext/viewer/session',{state,assertion:JSON.parse(atob(data))});
            if (sessionStorage.pending) localStorage.geoAgent = sessionStorage.pending;
            location.replace('/workspace');
        } catch { find('#callback').textContent = 'Не удалось подтвердить вход. Повторите попытку.'; }
    })();
}
if (find('#logout')) {
    find('details').ontoggle = async event => {
        if (!event.target.open) return;
        try {
            const response = await fetch('/api/auth/history');
            if (!response.ok) throw Error();
            const items = await response.json();
            find('#history').replaceChildren(...items.map(item => {
                const li = document.createElement('li');
                li.textContent = (item.action === 'SignedIn' ? 'Вход' : 'Выход') + ' · ' + new Date(item.time).toLocaleString('ru');
                return li;
            }));
        } catch { error('Не удалось получить историю.'); }
    };
    const expiry = new Date(find('time').dateTime);
    find('time').textContent = expiry.toLocaleString('ru');
    setTimeout(()=>location.replace('/auth/login?expired'),Math.max(0,expiry-Date.now()));
    window.onpageshow = e => { if(e.persisted) location.reload(); };
    find('#logout').onclick = async () => {
        try {
            await post('/api/auth/logout',{});
            localStorage.removeItem('geoAgent');
            sessionStorage.tried = '1';
            location.replace('/auth/login?manual');
        } catch { error('Выход не выполнен. Проверьте соединение.'); }
    };
    document.querySelectorAll('.copy').forEach(button=>button.onclick=async()=>{
        try {
            await navigator.clipboard.writeText(button.previousElementSibling.textContent);
            button.textContent='Скопировано';
        } catch { error('Скопируйте идентификатор вручную.'); }
    });
}
