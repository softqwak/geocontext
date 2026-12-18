const list = find('.list');
list.classList.toggle('compact', localStorage.compact === 'yes');
find('#filter').oninput = event => {
    const query = event.target.value.trim().toLowerCase();
    for (const row of list.children) row.hidden = !row.textContent.toLowerCase().includes(query);
    find('#empty').hidden = !!list.querySelector('p:not([hidden])');
};

find('#import').onchange = async event => {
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
const steps = [
    ['#session','Ваш кабинет','Здесь видны агент и срок сессии. Откройте «Историю входов» для проверки действий или «Настройки» для просмотра DID. Кнопка экскурсии всегда доступна здесь.'],
    ['#example','Пример уже готов','Нажмите «Контекст», чтобы изучить планы парка. Перейдите к запуску, результату и утверждению по ссылкам. Данные уже в вашем списке.'],
    ['#data','Добавьте материал','Раскройте «Материал». Введите сведения или выберите текстовый файл. Проверьте текст и нажмите «Сохранить».'],
    ['#problem','Задайте вопрос','В разделе «Задача» укажите, что нужно выяснить. Например, какая часть дорожки закрыта?'],
    ['#context','Соберите контекст','Введите название набора и отметьте версии материалов, по которым будете отвечать.'],
    ['#run','Запишите запуск','Выберите задачу и контекст. Введите условия проверки и ручной результат. После сохранения скопируйте адрес карточки.'],
    ['#claim','Обоснуйте вывод','Напишите утверждение и отметьте один или несколько результатов, которые его подтверждают.'],
    ['#versions','Найдите работу','Введите «Сосны» в поиск. Нажмите на текст записи, чтобы увидеть её версию, источники и связанные выводы.']
];
let position;
let original;
function showStep(i) {
    position = i;
    const [selector, title, hint] = steps[i];
    document.querySelectorAll('.spot').forEach(el => el.classList.remove('spot'));
    const target = find(selector);
    for (const detail of document.querySelectorAll('.step')) detail.open = detail === target;
    target.classList.add('spot');
    find('#counter').textContent = 'Экскурсия · ' + (i + 1) + ' из ' + steps.length;
    find('#guide-title').textContent = title;
    find('#hint').textContent = hint;
    find('#back').disabled = i === 0;
    find('#next').textContent = i === steps.length - 1 ? 'Готово' : 'Далее';
    target.scrollIntoView({block:'start'});
}
function startTour() {
    original = {scroll:scrollY, open:[...document.querySelectorAll('.step[open]')]};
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
    for (const detail of document.querySelectorAll('.step')) detail.open = original.open.includes(detail);
    window.scrollTo(0, original.scroll);
};
if (location.hash === '#tour' || !localStorage.geoTour) {
    if (location.hash === '#tour') history.replaceState(null, '', location.pathname + location.search);
    startTour();
}
