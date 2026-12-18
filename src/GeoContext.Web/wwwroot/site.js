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
    const agents = {'https://agent1.localhost':'Север', 'https://agent2.localhost':'Вега'};
    if (sessionStorage.agentOwner === find('#session').dataset.owner && sessionStorage.agentOrigin) {
        const origin = sessionStorage.agentOrigin;
        find('#agent').textContent = agents[origin] || 'Другой агент';
        find('#origin').textContent = origin;
    }
    if (find('#history')) (async () => {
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
    })();
    const expiry = new Date(find('time').dateTime);
    find('time').textContent = expiry.toLocaleTimeString('ru', {hour:'2-digit', minute:'2-digit'});
    setTimeout(()=>location.replace('/auth/login?expired'),Math.max(0,expiry-Date.now()));
    window.onpageshow = e => { if(e.persisted) location.reload(); };
    find('#logout').onclick = async () => {
        try {
            await post('/api/auth/logout',{});
            localStorage.removeItem('geoAgent');
            delete sessionStorage.agentOwner;
            delete sessionStorage.agentOrigin;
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
    if (find('#compact')) {
        find('#compact').checked = localStorage.compact === 'yes';
        find('#compact').onchange = e => localStorage.compact = e.target.checked ? 'yes' : 'no';
    }
    find('#tour').onclick = () => location.assign('/workspace#tour');
}
document.querySelectorAll('form[data-kind]').forEach(form => {
    form.onsubmit = async event => {
        event.preventDefault();
        const fields = new FormData(form);
        const kind = form.dataset.kind;
        const body = {kind, text:fields.get('text'), links:fields.getAll('links').map(x => JSON.parse(x))};
        if (kind === 'claim' && !body.links.length) {
            form.querySelector('[role=alert]').textContent = 'Отметьте хотя бы один результат для обоснования.';
            return;
        }
        if (kind === 'run') {
            body.question = {problem:JSON.parse(fields.get('problem')), context:JSON.parse(fields.get('context'))};
            Object.assign(body, {method:'Ручная проверка', methodVersion:'1', parameters:fields.get('parameters')});
        }
        const button = form.querySelector('button');
        button.disabled = true;
        try {
            const rows = await (await post('/api/research', body)).json();
            const {id, version} = rows.at(-1).key;
            location.assign('/workspace?id=' + id + '&version=' + version);
        } catch {
            button.disabled = false;
            form.querySelector('[role=alert]').textContent = 'Не удалось сохранить. Проверьте текст, основания, размер запроса и срок сессии.';
        }
    };
});
