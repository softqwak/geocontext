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
    ['.picker-list','Выбор и просмотр','Ищите по названию и содержимому, фильтруйте вид и источник. Кнопка i открывает состав контекста или основания результата.'],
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
const pickerKindLabels = {
    problem: 'Задача', context: 'Контекст', data: 'Материал',
    claim: 'Утверждение', run: 'Запуск', group: 'Составное исследование'
};
function createPickItem(row, mode, checked) {
    const value = JSON.stringify(row.key);
    const title = row.text;
    const sourceName = row.example ? 'Учебный пример' : 'Моя запись';
    const kindLabel = row.producedBy ? 'Результат' : (pickerKindLabels[row.kind] || row.kind);
    const item = document.createElement('div');
    item.className = 'pick-item' + (mode === 'single' ? ' pick-option' : '');
    if (mode === 'single') {
        item.setAttribute('role', 'option');
        item.setAttribute('aria-selected', 'false');
    }
    item.dataset.value = value;
    item.dataset.kind = row.kind;
    item.dataset.source = row.example ? 'example' : 'own';
    item.dataset.search = [title, row.kind, kindLabel, sourceName].join(' ').toLowerCase();
    const body = document.createElement('span');
    body.className = 'pick-body';
    const titleEl = document.createElement('span');
    titleEl.className = 'pick-title';
    titleEl.textContent = title;
    const meta = document.createElement('span');
    meta.className = 'pick-meta';
    const kindBadge = document.createElement('span');
    kindBadge.className = 'badge badge-soft';
    kindBadge.textContent = kindLabel;
    const sourceBadge = document.createElement('span');
    sourceBadge.className = 'badge ' + (row.example ? 'badge-warm' : 'badge-own');
    sourceBadge.textContent = sourceName;
    const versionEl = document.createElement('span');
    versionEl.className = 'pick-version';
    versionEl.textContent = 'v' + row.key.version;
    meta.append(kindBadge, sourceBadge, versionEl);
    body.append(titleEl, meta);
    if (mode === 'single') {
        const select = document.createElement('button');
        select.type = 'button';
        select.className = 'pick-select';
        select.append(body);
        item.append(select);
    } else {
        const label = document.createElement('label');
        label.className = 'pick-check';
        const input = document.createElement('input');
        Object.assign(input, {type: 'checkbox', name: 'links', value, checked});
        label.append(input, body);
        item.append(label);
    }
    const preview = document.createElement('button');
    preview.type = 'button';
    preview.className = 'pick-preview';
    preview.title = 'Посмотреть содержимое';
    preview.setAttribute('aria-label', 'Посмотреть содержимое: ' + title);
    preview.textContent = 'i';
    item.append(preview);
    const template = document.createElement('template');
    template.className = 'preview-template';
    const card = document.createElement('div');
    card.className = 'preview-card';
    const previewMeta = document.createElement('div');
    previewMeta.className = 'preview-meta';
    const previewKind = document.createElement('span');
    previewKind.className = 'badge';
    previewKind.textContent = kindLabel;
    const previewSource = document.createElement('span');
    previewSource.className = sourceBadge.className;
    previewSource.textContent = sourceName;
    previewMeta.append(previewKind, previewSource);
    const heading = document.createElement('h3');
    heading.textContent = title;
    card.append(previewMeta, heading);
    if (row.links && row.links.length) {
        const note = document.createElement('p');
        note.className = 'preview-note';
        note.textContent = (row.kind === 'context' ? 'Состав: ' : 'Связи: ') + row.links.length + ' версий.';
        card.append(note);
    }
    template.content.append(card);
    item.append(template);
    return item;
}
function applyPickerFilters(scope) {
    const query = (scope.querySelector('.picker-search')?.value || '').trim().toLowerCase();
    const source = scope.querySelector('.picker-source')?.value || '';
    const kind = scope.querySelector('.picker-kind')?.value || '';
    const items = [...scope.querySelectorAll('.pick-item')];
    let visible = 0;
    for (const item of items) {
        const show = (!query || (item.dataset.search || '').toLowerCase().includes(query))
            && (!source || item.dataset.source === source)
            && (!kind || item.dataset.kind === kind);
        item.hidden = !show;
        if (show) visible++;
    }
    const count = scope.querySelector('.picker-count');
    if (count) count.textContent = 'Показано ' + visible + ' из ' + items.length;
    const empty = scope.querySelector('.picker-empty');
    if (empty) empty.hidden = visible !== 0;
}
function updateRunSummary() {
    const summary = find('#run-summary');
    if (!summary) return;
    const problem = find('#run select[name=problem]');
    const context = find('#run select[name=context]');
    const valueOf = select => select?.value ? (select.selectedOptions[0]?.textContent?.trim() || 'Выбрано') : '';
    const rows = [['Задача', valueOf(problem), 'Не выбрана'], ['Контекст', valueOf(context), 'Не выбран']];
    summary.replaceChildren(...rows.map(([label, value, empty]) => {
        const item = document.createElement('div');
        item.className = 'summary-item' + (value ? '' : ' empty');
        const eyebrow = document.createElement('span');
        eyebrow.className = 'eyebrow';
        eyebrow.textContent = label;
        const text = document.createElement('strong');
        text.textContent = value || empty;
        item.append(eyebrow, text);
        return item;
    }));
}
function selectPicker(scope, value) {
    const select = scope.querySelector('.picker-native');
    if (!select) return;
    select.value = value;
    for (const item of scope.querySelectorAll('.pick-option')) {
        const selected = item.dataset.value === value;
        item.classList.toggle('selected', selected);
        item.setAttribute('aria-selected', String(selected));
    }
    const picked = scope.querySelector('[data-picked]');
    if (picked) {
        picked.textContent = value ? (select.selectedOptions[0]?.textContent?.trim() || 'Выбрано') : 'Не выбрано';
        picked.classList.toggle('is-set', !!value);
    }
    updateRunSummary();
}
function updateChoiceSummary(kind) {
    const step = document.getElementById(kind);
    if (!step) return;
    const fieldset = step.querySelector('.picker-choice');
    if (!fieldset) return;
    const selected = [...fieldset.querySelectorAll('input[name=links]')].filter(input => input.checked);
    for (const count of step.querySelectorAll('[data-selected-count]')) count.textContent = String(selected.length);
    const summary = document.getElementById(kind + '-selected');
    if (!summary) return;
    summary.replaceChildren();
    if (!selected.length) {
        const empty = document.createElement('p');
        empty.className = 'aside-empty';
        empty.textContent = kind === 'claim'
            ? 'Отметьте один или несколько результатов слева.'
            : 'Пока ничего не выбрано. Отметьте материалы или вложенные контексты слева.';
        summary.append(empty);
        return;
    }
    for (const input of selected) {
        const item = input.closest('.pick-item');
        const row = document.createElement('div');
        row.className = 'selected-item';
        const badge = document.createElement('span');
        badge.className = 'badge badge-soft';
        badge.textContent = item?.dataset.kind ? (pickerKindLabels[item.dataset.kind] || item.dataset.kind) : 'Версия';
        const title = document.createElement('span');
        title.textContent = item?.querySelector('.pick-title')?.textContent || input.value;
        const remove = document.createElement('button');
        remove.type = 'button';
        remove.className = 'selected-remove';
        remove.title = 'Убрать из выбора';
        remove.setAttribute('aria-label', 'Убрать из выбора: ' + title.textContent);
        remove.textContent = '×';
        remove.onclick = () => {
            input.checked = false;
            input.dispatchEvent(new Event('change', {bubbles: true}));
        };
        row.append(badge, title, remove);
        summary.append(row);
    }
}
function initializePickers() {
    for (const scope of document.querySelectorAll('.picker-choice, .picker-field')) {
        for (const control of scope.querySelectorAll('.picker-search, .picker-kind, .picker-source')) {
            control.oninput = () => applyPickerFilters(scope);
            control.onchange = () => applyPickerFilters(scope);
        }
        applyPickerFilters(scope);
        scope.addEventListener('click', event => {
            const preview = event.target.closest('.pick-preview');
            if (preview) {
                event.preventDefault();
                const template = preview.closest('.pick-item')?.querySelector('.preview-template');
                const body = find('#preview-body');
                const dialog = find('#preview');
                if (template && body && dialog) {
                    body.replaceChildren(template.content.cloneNode(true));
                    dialog.showModal();
                }
                return;
            }
            if (scope.classList.contains('picker-field')) {
                const button = event.target.closest('.pick-select');
                if (button) {
                    const option = button.closest('.pick-option');
                    if (option) selectPicker(scope, option.dataset.value);
                }
            }
        });
        if (scope.classList.contains('picker-choice')) {
            scope.addEventListener('change', event => {
                if (event.target.matches('input[name=links]')) updateChoiceSummary(scope.dataset.choice);
            });
        } else {
            const select = scope.querySelector('.picker-native');
            if (select) selectPicker(scope, select.value);
        }
    }
    for (const kind of ['context', 'claim']) if (document.getElementById(kind)) updateChoiceSummary(kind);
    updateRunSummary();
}
// Добавляем именно сохранённую версию, не сбрасывая выбор на других этапах.
function continueResearch(row) {
    const {id, version} = row.key;
    const value = JSON.stringify(row.key);
    const saved = document.createElement('a');
    saved.href = '/workspace?id=' + id + '&version=' + version;
    saved.textContent = 'Открыть сохранённую версию ↗';
    find('#saved').replaceChildren('Сохранено. ', saved);
    if (row.kind === 'data') {
        const fieldset = find('#context .picker-choice');
        const list = fieldset?.querySelector('.picker-list');
        if (list) {
            list.prepend(createPickItem(row, 'multi', true));
            applyPickerFilters(fieldset);
            updateChoiceSummary('context');
        }
    } else if (row.kind === 'problem' || row.kind === 'context') {
        const scope = find('#run .picker-field[data-picker="' + row.kind + '"]');
        const select = scope?.querySelector('.picker-native');
        if (select) {
            select.add(new Option(row.text, value, false, true), 1);
            const list = scope.querySelector('.picker-list');
            if (list) list.prepend(createPickItem(row, 'single', false));
            applyPickerFilters(scope);
            selectPicker(scope, value);
        }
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

    if (find('.list')) initializeCatalog();
    if (typeof window.initializeKnowledge === 'function') window.initializeKnowledge();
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
    initializePickers();

    document.querySelectorAll('form[data-kind]').forEach(form => {
        form.onsubmit = async event => {
            event.preventDefault();
            const fields = new FormData(form);
            const kind = form.dataset.kind;
            const create = find('#create');
            const editId = create?.dataset.editId;
            const editVersion = Number(create?.dataset.editVersion);
            const editKind = create?.dataset.editKind;
            const isEditing = Boolean(editId && editKind === kind);
            const message = form.querySelector('[role=alert]');
            message.textContent = '';
            const body = {kind, text:fields.get('text'), links:fields.getAll('links').map(x => JSON.parse(x))};
            if (isEditing) body.previous = {id: editId, version: editVersion};
            if (kind === 'claim' && !body.links.length) {
                message.textContent = 'Отметьте хотя бы один результат для обоснования.';
                return;
            }
            if (kind === 'run') {
                const problem = fields.get('problem');
                const context = fields.get('context');
                if (!problem || !context) {
                    message.textContent = 'Выберите задачу и контекст.';
                    return;
                }
                body.question = {problem:JSON.parse(problem), context:JSON.parse(context)};
                Object.assign(body, {method:'Ручная проверка', methodVersion:'1', parameters:fields.get('parameters')});
            }
            const button = form.querySelector('.form-actions button');
            button.disabled = true;
            try {
                const rows = await (await post('/api/research', body)).json();
                if (!form.isConnected) return;
                if (isEditing) {
                    const {id, version} = rows[0].key;
                    navigate(new URL('/workspace?id=' + id + '&version=' + version, location.origin));
                    return;
                }
                if (['problem','data','context'].includes(kind)) {
                    form.reset();
                    if (kind === 'context') updateChoiceSummary('context');
                    button.disabled = false;
                    continueResearch(rows[0]);
                    return;
                }
                const {id, version} = rows.at(-1).key;
                navigate(new URL('/workspace?id=' + id + '&version=' + version, location.origin));
            } catch {
                button.disabled = false;
                message.textContent = 'Не удалось сохранить. Проверьте текст, основания, размер запроса и срок сессии.';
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
