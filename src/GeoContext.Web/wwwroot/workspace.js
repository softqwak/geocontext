function applyTheme(dark) {
    document.documentElement.classList.toggle('dark', dark);
    const radio = find(dark ? '#appearance [value=dark]' : '#appearance [value=light]');
    if (radio) radio.checked = true;
    find('#theme').textContent = dark ? '☀' : '☾';
    find('#theme').setAttribute('aria-pressed', String(dark));
}

find('#theme').onclick = () => {
    setTheme(!document.documentElement.classList.contains('dark'));
};
function setTheme(dark) {
    localStorage.geoTheme = dark ? 'dark' : 'light';
    applyTheme(dark);
};

const guide = find('#guide');
const tips = [
    ['.topbar','Навигация','Нажмите на название сервиса для возврата в кабинет. Лупа ищет по всем вашим объектам. Нажмите «…» для всех разделов, луну или солнце для смены темы.'],
    ['#start','Начните с вопроса','Откройте «Новое исследование». Задайте вопрос, соберите источники и сохраните ручной результат.'],
    ['#lesson','Изучите пример','Откройте три примера. В первом сравните составное исследование с тремя запусками.'],
    ['#mine','Найдите работу','Здесь собраны исследования. Для отдельных задач, материалов, запусков и результатов используйте разделы наверху.'],
    ['#steps','Выберите этап','Нажмите на номер этапа. Можно начать с задачи или сразу выбрать существующие версии в «Запуске».'],
    ['.step:not([hidden])','Текущий этап','Прочитайте подсказку под заголовком. Заполните поля и нажмите «Сохранить». Для каждого нового источника вернитесь к шагу «Материал».'],
    ['.lessons','Три примера','Выберите маяк для составного исследования, парк для одиночной проверки или реку для повторного запуска.'],
    ['#compound','Общая задача','Нажмите на название работы или откройте одну из трёх проверок. Последняя использует результаты двух предыдущих.'],
    ['#example','Пример проверки','Сравните отрезки на схеме. Нажмите «Контекст», чтобы открыть исходные планы, или «Запуск», чтобы увидеть условия сравнения.'],
    ['#walkthrough','Ход работы','Нажмите на запись, чтобы увидеть её связи с другими шагами.'],
    ['#versions','Поиск в разделе','Введите часть текста или короткий код. Нажмите на найденную запись, чтобы открыть точную версию.'],
    ['.record','Карточка версии','Ссылки ведут к связанным объектам. Адрес карточки можно сохранить, он всегда указывает на эту версию.'],
    ['#compact','Вид каталога','Включите компактный режим, чтобы видеть больше записей без прокрутки.'],
    ['#history','История','Проверьте время последних входов и выходов в своём часовом поясе.'],
    ['#session','Ваша сессия','Посмотрите срок сессии, откройте историю входов или перейдите в настройки.']
];
let steps, position;
let original;
function showStep(i) {
    position = i;
    const [selector, title, hint] = steps[i];
    document.querySelectorAll('.spot').forEach(el => el.classList.remove('spot'));
    const target = find(selector);
    target.classList.add('spot');
    find('#counter').textContent = 'Экскурсия · ' + (i + 1) + ' из ' + steps.length;
    find('#guide-title').textContent = title;
    find('#hint').textContent = hint;
    find('#back').disabled = i === 0;
    find('#next').textContent = i === steps.length - 1 ? 'Готово' : 'Далее';
    target.scrollIntoView({block:'start'});
}
function startTour() {
    steps = tips.filter(([selector]) => find(selector));
    original = scrollY;
    localStorage.geoTour = 'seen';
    guide.showModal();
    showStep(0);
    find('#next').focus({preventScroll:true});
}
find('#tour').onclick = startTour;
find('#skip').onclick = () => guide.close();
find('#back').onclick = () => showStep(position - 1);
find('#next').onclick = () => position + 1 === steps.length ? guide.close() : showStep(position + 1);
guide.onclose = () => {
    find('.spot')?.classList.remove('spot');
    window.scrollTo(0, original);
};
function selectStep(kind) {
    for (const button of document.querySelectorAll('[data-step]')) {
        const active = button.dataset.step === kind;
        button.setAttribute('aria-pressed', String(active));
        document.getElementById(button.dataset.step).hidden = !active;
    }
    history.replaceState(null, '', '#' + kind);
}
// Добавляем именно сохранённую версию, не сбрасывая выбор на других этапах.
function continueResearch(row) {
    const {id, version} = row.key;
    const value = JSON.stringify(row.key);
    const title = row.text + ' · v' + version + ' · ' + id.slice(0, 8);
    const saved = document.createElement('a');
    saved.href = '/workspace?id=' + id + '&version=' + version;
    saved.textContent = 'Открыть сохранённую версию ↗';
    find('#saved').replaceChildren('Сохранено. ', saved);
    if (row.kind === 'data') {
        const input = document.createElement('input');
        Object.assign(input, {type:'checkbox', name:'links', value, checked:true});
        const label = document.createElement('label');
        label.append(input, title);
        find('#context legend').after(label);
    } else {
        const select = find('#run select[name=' + row.kind + ']');
        select.add(new Option(title, value, false, true), 1);
    }
    selectStep({problem:'data', data:'context', context:'run'}[row.kind]);
}


function initializeContent() {
    applyTheme(localStorage.geoTheme === 'dark');
    const size = localStorage.geoSize || 'large';
    document.documentElement.dataset.size = size;
    for (const option of document.querySelectorAll('#size input')) {
        option.checked = option.value === size;
        option.onchange = () => {
            localStorage.geoSize = option.value;
            document.documentElement.dataset.size = option.value;
        };
    }
    for (const option of document.querySelectorAll('#appearance input')) {
        option.onchange = () => setTheme(option.value === 'dark');
    }
    const historyList = find('#history');
    if (historyList) (async () => {
        try {
            const response = await fetch('/api/auth/history');
            if (!response.ok) throw Error();
            const items = await response.json();
            historyList.replaceChildren(...items.map(item => {
                const li = document.createElement('li');
                li.textContent = (item.action === 'SignedIn' ? 'Вход' : 'Выход') + ' · ' + new Date(item.time).toLocaleString('ru');
                return li;
            }));
        } catch { if (historyList.isConnected) error('Не удалось получить историю.'); }
    })();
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

    for (const field of document.querySelectorAll('.narrow')) {
        field.oninput = () => {
            const query = field.value.trim().toLowerCase();
            const select = field.dataset.select;
            const options = field.form.querySelectorAll(select ? 'select[name=' + select + '] option' : 'fieldset label');
            for (const option of options) {
                option.hidden = option.value !== '' && !option.textContent.toLowerCase().includes(query);
            }
        };
        field.form.addEventListener('reset', () => setTimeout(() => field.oninput(), 0));
    }
    const list = find('.list');
    list?.classList.toggle('compact', localStorage.compact === 'yes');
    if (list) find('#filter').oninput = event => {
        const query = event.target.value.trim().toLowerCase();
        for (const row of list.children) row.hidden = !row.textContent.toLowerCase().includes(query);
        find('#empty').hidden = !!list.querySelector('p:not([hidden])');
    };

    if (find('#import')) find('#import').onchange = async event => {
        const input = event.target;
        const file = input.files[0];
        if (!file) return;
        const text = find('#data textarea');
        const message = find('#data [role=alert]');
        try {
            if (file.size > 6000 || !/\.(txt|csv|json|geojson|md)$/i.test(file.name)) throw Error();
            const content = new TextDecoder('utf-8', {fatal:true}).decode(await file.arrayBuffer());
            const value = file.name + '\n' + content;
            if (!content.trim() || content.includes('\0') || value.length > text.maxLength) throw Error();
            if (text.value && !confirm('Заменить введённый текст содержимым файла?')) return;
            text.value = value;
            message.textContent = '';
            text.focus();
        } catch {
            message.textContent = 'Выберите непустой TXT, CSV, JSON, GeoJSON или MD в UTF-8 до 1 500 символов вместе с именем.';
        } finally {
            input.value = '';
        }
    };

    if (find('#start') && !localStorage.geoTour) startTour();

    if (find('#steps')) {
        const buttons = [...document.querySelectorAll('[data-step]')];
        for (const button of buttons) button.onclick = () => selectStep(button.dataset.step);
        const basis = new URLSearchParams(location.search).get('basis');
        if (basis) {
            for (const input of document.querySelectorAll('#claim input[name=links]')) {
                input.checked = JSON.parse(input.value).Id === basis;
            }
        }
        selectStep(buttons.find(b => '#' + b.dataset.step === location.hash)?.dataset.step || 'problem');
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
                if (!form.isConnected) return;
                if (['problem','data','context'].includes(kind)) {
                    form.reset();
                    button.disabled = false;
                    continueResearch(rows[0]);
                    return;
                }
                const {id, version} = rows.at(-1).key;
                navigate(new URL('/workspace?id=' + id + '&version=' + version, location.origin));
            } catch {
                button.disabled = false;
                form.querySelector('[role=alert]').textContent = 'Не удалось сохранить. Проверьте текст, основания, размер запроса и срок сессии.';
            }
        };
    });
}

// Сервер заново проверяет сессию для каждого перехода. Чужую сессию в старую оболочку не вставляем.
let pending;
async function navigate(url, restore = false) {
    pending?.abort();
    const request = new AbortController();
    pending = request;
    try {
        const response = await fetch(url, {signal:request.signal, cache:'no-store'});
        const page = new DOMParser().parseFromString(await response.text(), 'text/html');
        if (request.signal.aborted) return;
        const session = page.querySelector('#session');
        if (!response.ok || response.redirected || !session ||
            session.dataset.owner !== find('#session').dataset.owner ||
            session.querySelector('time').dateTime !== find('#session time').dateTime) {
            location.replace(url.href);
            return;
        }
        if (guide.open) guide.close();
        if (finder.open) finder.close();
        more.open = false;
        find('.content').replaceWith(page.querySelector('.content'));
        document.title = page.title;
        if (!restore) history.pushState(null, '', url.href);
        for (const link of document.querySelectorAll('#categories a, aside nav a')) {
            if (link.pathname === url.pathname) link.setAttribute('aria-current', 'page');
            else link.removeAttribute('aria-current');
        }
        initializeContent();
        const heading = find('.content h1');
        heading.tabIndex = -1;
        heading.focus({preventScroll:true});
        window.scrollTo(0, 0);
    } catch {
        if (!request.signal.aborted) location.assign(url.href);
    }
}

document.addEventListener('click', event => {
    if (!more.contains(event.target)) more.open = false;
    const link = event.target.closest('a[href]');
    if (!link || link.target || link.hasAttribute('download') || event.defaultPrevented ||
        event.button !== 0 || event.ctrlKey || event.shiftKey || event.altKey || event.metaKey) return;
    const url = new URL(link.href);
    if (url.origin !== location.origin ||
        !(/^\/workspace(\/|$)/.test(url.pathname) || ['/history','/settings'].includes(url.pathname))) return;
    event.preventDefault();
    navigate(url);
});
const more = find('#more');
const finder = find('#finder');
const query = find('#query');
const scope = find('#scope');
const matches = find('#matches');
const count = find('#count');
const kinds = {group:'Составное исследование', run:'Элементарное исследование · Запуск',
    data:'Материал', problem:'Задача', context:'Контекст', claim:'Утверждение'};

function renderMatches(rows) {
    const term = query.value.toLowerCase().trim();
    const type = scope.value;
    const links = [];
    for (const row of rows) {
        const {id, version} = row.key;
        const label = row.producedBy ? 'Результат' : kinds[row.kind];
        const title = label + ' · v' + version + ' · ' + id.slice(0, 8);
        if (type && !(type === 'research' ? row.question : type === 'results' ? row.producedBy :
            type === row.kind && !(type === 'data' && row.producedBy))) continue;
        const fields = [title, id, row.text, row.execution?.method, row.execution?.parameters, row.execution?.failure];
        if (!fields.join(' ').toLowerCase().includes(term)) continue;
        const link = document.createElement('a');
        link.href = '/workspace?id=' + id + '&version=' + version;
        const heading = document.createElement('strong');
        heading.textContent = title;
        link.append(heading, row.text);
        links.push(link);
    }
    matches.replaceChildren(...links);
    count.textContent = links.length ? 'Найдено · ' + links.length : 'Совпадений нет';
}
find('#search').onclick = async () => {
    finder.showModal();
    query.focus();
    count.textContent = 'Поиск…';
    const request = new AbortController();
    finder.onclose = () => {
        request.abort();
        matches.replaceChildren();
        query.oninput = scope.onchange = null;
        query.value = scope.value = '';
    };
    try {
        const response = await fetch('/api/research', {signal:request.signal, cache:'no-store'});
        if (response.status === 401) return location.replace('/auth/login?expired');
        if (!response.ok) throw Error();
        const rows = await response.json();
        if (request.signal.aborted) return;
        if (rows.some(row => row.owner !== find('#session').dataset.owner)) return location.reload();
        rows.reverse();
        query.oninput = scope.onchange = () => renderMatches(rows);
        renderMatches(rows);
    } catch {
        if (!request.signal.aborted) count.textContent = 'Не удалось получить список объектов.';
    }
};
document.addEventListener('keydown', event => {
    if (event.key === 'Escape' && more.open) {
        more.open = false;
        more.querySelector('summary').focus();
    }
});
window.addEventListener('popstate', () => navigate(new URL(location.href), true));
initializeContent();
