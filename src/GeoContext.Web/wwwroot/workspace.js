function applyTheme(dark) {
    document.documentElement.classList.toggle('dark', dark);
    find('#theme').textContent = dark ? '☀' : '☾';
    find('#theme').setAttribute('aria-pressed', String(dark));
}
applyTheme(localStorage.geoTheme === 'dark');
find('#theme').onclick = () => {
    const dark = !document.documentElement.classList.contains('dark');
    localStorage.geoTheme = dark ? 'dark' : 'light';
    applyTheme(dark);
};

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

const guide = find('#guide');
const tips = [
    ['.topbar','Навигация','Нажмите на название сервиса для возврата в кабинет. Луна и солнце меняют тему, знак вопроса открывает подсказки текущей страницы.'],
    ['#start','Начните с вопроса','Откройте «Новое исследование». Задайте вопрос, соберите источники и сохраните ручной результат.'],
    ['#lesson','Изучите пример','Нажмите на панель с парком «Сосны». Открывайте шаги от исходных планов до обоснованного вывода.'],
    ['#mine','Найдите работу','Здесь собраны исследования. Для отдельных задач, материалов, запусков и результатов используйте разделы наверху.'],
    ['#steps','Выберите этап','Нажмите на номер этапа. Можно начать с задачи или сразу выбрать существующие версии в «Запуске».'],
    ['.step:not([hidden])','Текущий этап','Прочитайте подсказку под заголовком. Заполните поля и нажмите «Сохранить». Для каждого нового источника вернитесь к шагу «Материал».'],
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
if (find('#start') && !localStorage.geoTour) startTour();

function selectStep(kind) {
    for (const button of document.querySelectorAll('[data-step]')) {
        const active = button.dataset.step === kind;
        button.setAttribute('aria-pressed', String(active));
        document.getElementById(button.dataset.step).hidden = !active;
    }
    history.replaceState(null, '', '#' + kind);
}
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
            if (['problem','data','context'].includes(kind)) {
                form.reset();
                button.disabled = false;
                continueResearch(rows[0]);
                return;
            }
            const {id, version} = rows.at(-1).key;
            location.assign('/workspace?id=' + id + '&version=' + version);
        } catch {
            button.disabled = false;
            form.querySelector('[role=alert]').textContent = 'Не удалось сохранить. Проверьте текст, основания, размер запроса и срок сессии.';
        }
    };
});
