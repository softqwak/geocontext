const find = s => document.querySelector(s);
const error = message => find('#error').textContent = message;
async function post(url, body) {
    const response = await fetch(url, {method:'POST', headers:{'Content-Type':'application/json'}, body:JSON.stringify(body)});
    if (!response.ok) throw Error();
    return response;
}
if (find('#login')) {
    const form = find('#login'), custom = find('#custom');
    const registration = find('.register');
    const builtIn = (form.dataset.agents || '').split(' ').filter(Boolean);
    form.oninput = () => {
        const address = form.elements.agent.value === 'other' ? custom.value : form.elements.agent.value;
        registration.hidden = true;
        try {
            const url = new URL(address);
            if (url.protocol === 'https:' && !url.username && !url.password) {
                registration.href = url.origin + '/setup';
                registration.hidden = false;
            }
        } catch { /* Ждём полного адреса. */ }
    };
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
    if (!location.search && !sessionStorage.tried && builtIn.includes(hint))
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
            const assertion = JSON.parse(atob(data));
            await post('/api/geocontext/viewer/session',{state,assertion});
            if (sessionStorage.pending) {
                localStorage.geoAgent = sessionStorage.pending;
                sessionStorage.agentOwner = assertion.agentDid;
                sessionStorage.agentOrigin = sessionStorage.pending;
                delete sessionStorage.pending;
            }
            location.replace('/workspace');
        } catch { find('#callback').textContent = 'Не удалось подтвердить вход. Повторите попытку.'; }
    })();
}
if (find('#logout')) {
    const agents = Object.assign(
        {'https://agent1.localhost':'Север', 'https://agent2.localhost':'Вега'},
        Object.fromEntries((find('#session').dataset.agents || '').split('|').filter(Boolean).map(item => {
            const index = item.indexOf('=');
            return [item.slice(0, index), item.slice(index + 1)];
        })));
    if (sessionStorage.agentOwner === find('#session').dataset.owner && sessionStorage.agentOrigin) {
        const origin = sessionStorage.agentOrigin;
        find('#agent').textContent = agents[origin] || 'Другой агент';
        find('#origin').textContent = origin;
        if (origin.startsWith('https://')) {
            find('.register').href = new URL('/setup', origin).href;
            find('.register').hidden = false;
        }
    }
    const expiry = new Date(find('time').dateTime);
    find('time').textContent = expiry.toLocaleTimeString('ru', {hour:'2-digit', minute:'2-digit'});
    setTimeout(()=>location.replace('/auth/login?expired'),Math.max(0,expiry-Date.now()));
    window.onpageshow = e => { if(e.persisted) location.reload(); };
    find('#switch-agent').onclick = find('#logout').onclick = async event => {
        try {
            await post('/api/auth/logout',{});
            localStorage.removeItem('geoAgent');
            delete sessionStorage.agentOwner;
            delete sessionStorage.agentOrigin;
            sessionStorage.tried = '1';
            location.replace(event.target.id === 'switch-agent' ? '/auth/login?manual#login' : '/auth/login?manual');
        } catch { error('Выход не выполнен. Проверьте соединение.'); }
    };
}
