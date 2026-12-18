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
const root = document.documentElement;
function applyNav() {
    const rail = localStorage.geoNav === 'rail';
    root.classList.toggle('nav-rail', rail);
    const collapse = find('#collapse');
    if (collapse) {
        collapse.textContent = rail ? '›' : '‹';
        collapse.setAttribute('aria-expanded', String(!rail));
        const label = rail ? 'Развернуть боковую панель' : 'Свернуть боковую панель';
        collapse.title = label;
        collapse.setAttribute('aria-label', label);
    }
}
function setNavOpen(open) {
    root.classList.toggle('nav-open', open);
    find('#menu')?.setAttribute('aria-expanded', String(open));
}
function applyCompact() {
    const compact = localStorage.compact === 'yes';
    for (const list of document.querySelectorAll('.list')) list.classList.toggle('compact', compact);
    const box = find('#compact');
    if (box) box.checked = compact;
    const toggle = find('#compact-toggle');
    if (toggle) {
        toggle.setAttribute('aria-pressed', String(compact));
        toggle.title = compact ? 'Показать обычный вид' : 'Показать компактный вид';
    }
}
find('#collapse')?.addEventListener('click', () => {
    localStorage.geoNav = localStorage.geoNav === 'rail' ? 'full' : 'rail';
    applyNav();
});
find('#menu')?.addEventListener('click', () => setNavOpen(!root.classList.contains('nav-open')));
find('#nav-backdrop')?.addEventListener('click', () => setNavOpen(false));
applyNav();

const guide = find('#guide');
const tips = [
    ['.topbar','Навигация','Нажмите на название сервиса для возврата в кабинет. Все каталоги собраны в меню слева. Кнопка «‹» сворачивает меню до значков, лупа ищет по всем вашим объектам, «…» открывает дополнительные разделы, а луна или солнце меняет тему.'],
    ['#start','Начните с вопроса','Откройте «Новое исследование». Задайте вопрос, соберите источники и сохраните ручной результат.'],
    ['#lesson','Изучите пример','Откройте три примера. В первом сравните составное исследование с тремя запусками.'],
    ['#mine','Найдите работу','Здесь собраны исследования. Для отдельных задач, материалов, запусков и результатов используйте разделы наверху.'],
    ['#steps','Выберите этап','Нажмите на номер этапа. Можно начать с задачи или сразу выбрать существующие версии в «Запуске».'],
    ['.step:not([hidden])','Текущий этап','Прочитайте подсказку под заголовком. Заполните поля и нажмите «Сохранить». Для каждого нового источника вернитесь к шагу «Материал».'],
    ['.lessons','Три примера','Выберите маяк для составного исследования, парк для одиночной проверки или реку для повторного запуска.'],
    ['#compound','Общая задача','Нажмите на название работы или откройте одну из трёх проверок. Последняя использует результаты двух предыдущих.'],
    ['#example','Пример проверки','Сравните отрезки на схеме. Нажмите «Контекст», чтобы открыть исходные планы, или «Запуск», чтобы увидеть условия сравнения.'],
    ['#walkthrough','Ход работы','Нажмите на запись, чтобы увидеть её связи с другими шагами.'],
    ['#versions','Поиск в разделе','Введите текст или код, выберите период и источник. Кнопка i открывает сведения о версии.'],
    ['#compact-toggle','Плотность списка','Компактный вид скрывает описания и показывает больше записей. Выбор сохраняется в браузере.'],
    ['.record','Карточка версии','Ссылки ведут к связанным объектам. Адрес карточки можно сохранить, он всегда указывает на эту версию.'],
    ['#compact','Вид каталога','Включите компактный режим, чтобы видеть больше записей без прокрутки.'],
    ['#history','История','Проверьте время последних входов и выходов в своём часовом поясе.'],
    ['#session summary','Профиль','Нажмите на значок пользователя для просмотра сессии, истории и настроек или смены агента.']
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
    const title = row.text;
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
    const compactBox = find('#compact');
    if (compactBox) {
        compactBox.checked = localStorage.compact === 'yes';
        compactBox.onchange = e => {
            localStorage.compact = e.target.checked ? 'yes' : 'no';
            applyCompact();
        };
    }
    const compactToggle = find('#compact-toggle');
    if (compactToggle) compactToggle.onclick = () => {
        localStorage.compact = localStorage.compact === 'yes' ? 'no' : 'yes';
        applyCompact();
    };
    applyCompact();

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
    if (find('.list')) initializeCatalog();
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
        if (metadata.open) metadata.close();
        profile.open = false;
        more.open = false;
        setNavOpen(false);
        find('.content').replaceWith(page.querySelector('.content'));
        for (const badge of document.querySelectorAll('#categories [data-count]')) {
            const fresh = page.querySelector('#categories [data-count="' + badge.dataset.count + '"]');
            if (fresh) badge.textContent = fresh.textContent;
        }
        document.title = page.title;
        if (!restore) history.pushState(null, '', url.href);
        for (const link of document.querySelectorAll('#categories a, #session nav a')) {
            const target = new URL(link.href, location.origin);
            const active = target.origin === url.origin && target.pathname === url.pathname && target.search === url.search;
            if (active) link.setAttribute('aria-current', 'page');
            else link.removeAttribute('aria-current');
        }
        initializeContent();
        const heading = find('.content h1');
        heading.tabIndex = -1;
        if (!find('#scope')) heading.focus({preventScroll:true});
        window.scrollTo(0, 0);
    } catch {
        if (!request.signal.aborted) location.assign(url.href);
    }
}

document.addEventListener('click', event => {
    if (!more.contains(event.target)) more.open = false;
    if (!profile.contains(event.target)) profile.open = false;
    const link = event.target.closest('a[href]');
    if (!link || link.target || link.hasAttribute('download') || event.defaultPrevented ||
        event.button !== 0 || event.ctrlKey || event.shiftKey || event.altKey || event.metaKey) return;
    if (link.closest('#categories') || link.closest('#more')) setNavOpen(false);
    const url = new URL(link.href);
    if (url.origin !== location.origin ||
        !(/^\/workspace(\/|$)/.test(url.pathname) || ['/history','/settings'].includes(url.pathname))) return;
    event.preventDefault();
    navigate(url);
});
const more = find('#more');
const profile = find('#session');
const metadata = find('#metadata');
document.addEventListener('keydown', event => {
    if (event.key !== 'Escape') return;
    if (root.classList.contains('nav-open')) setNavOpen(false);
    for (const menu of [more, profile]) {
        if (menu.open) {
            menu.open = false;
            menu.querySelector('summary').focus();
        }
    }
});

document.addEventListener('click', event => {
    const trigger = event.target.closest('.info');
    if (!trigger) return;
    const {id, version, created, kind} = trigger.dataset;
    find('#meta-kind').textContent = kind;
    find('#meta-id').textContent = id;
    find('#meta-version').textContent = version;
    find('#meta-date').textContent = new Date(created).toLocaleString('ru');
    const copy = find('.copy-link');
    copy.textContent = 'Скопировать ссылку на версию';
    copy.onclick = async () => {
        const url = new URL('/workspace?id=' + id + '&version=' + version, location.origin);
        try {
            await navigator.clipboard.writeText(url.href);
            copy.textContent = 'Ссылка скопирована';
        } catch { copy.textContent = url.href; }
    };
    metadata.showModal();
});

function initializeCatalog() {
    const form = find('.filters');
    const list = find('.list');
    const count = find('#count');
    const days = new Map();
    const formatter = new Intl.DateTimeFormat('ru', {day:'numeric', month:'long', year:'numeric'});
    const entries = [...list.children].map(card => {
        const info = card.querySelector('.info').dataset;
        const created = new Date(info.created);
        const day = formatter.format(created);
        if (!days.has(day)) {
            const heading = document.createElement('h2');
            heading.textContent = day;
            days.set(day, heading);
            card.before(heading);
        }
        const text = [card.textContent, info.id, info.kind, card.dataset.fields].join(' ').toLowerCase();
        return {card, created, day, text};
    });
    function update() {
        const term = find('#filter').value.toLowerCase().trim();
        const type = find('#scope')?.value;
        const state = find('#state')?.value;
        const source = find('#source').value;
        const period = Number(find('#period').value);
        const start = new Date();
        start.setHours(0, 0, 0, 0);
        start.setDate(start.getDate() - period + 1);
        let total = 0;
        for (const heading of days.values()) heading.hidden = true;
        for (const {card, created, day, text} of entries) {
            const data = card.dataset;
            card.hidden = !text.includes(term) || !!(type && !data.scope.split(' ').includes(type)) ||
                !!(state && data.state !== state) || !!(source && data.source !== source) ||
                !!(period && created < start);
            if (card.hidden) continue;
            days.get(day).hidden = false;
            total++;
        }
        count.textContent = total ? 'Найдено · ' + total : 'Совпадений нет';
    }
    form.oninput = update;
    form.onsubmit = event => event.preventDefault();
    form.onreset = () => queueMicrotask(update);
    update();
    if (find('#scope')) find('#filter').focus({preventScroll:true});
}
window.addEventListener('popstate', () => navigate(new URL(location.href), true));
initializeContent();
