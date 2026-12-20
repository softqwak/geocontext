/* Клиентские сценарии библиотеки документов, смыслового поиска и RAG-запуска. */
(() => {
    let timers = [];
    let controller;
    let runController;

    const clearTimers = () => {
        for (const timer of timers) clearInterval(timer);
        timers = [];
    };

    const jsonHeaders = {'Content-Type': 'application/json'};

    async function errorText(response, fallback) {
        try {
            const data = await response.json();
            return data.error || fallback;
        } catch {
            return fallback;
        }
    }

    function highlight(text, query) {
        const wrapper = document.createElement('p');
        const terms = query.toLowerCase().split(/\s+/).filter(word => word.length > 2);
        if (!terms.length) {
            wrapper.textContent = text;
            return wrapper;
        }
        // Собираем узлы вручную, без вставки HTML из документа.
        const lower = text.toLowerCase();
        let cursor = 0;
        while (cursor < text.length) {
            let best = -1;
            let bestTerm = '';
            for (const term of terms) {
                const position = lower.indexOf(term, cursor);
                if (position >= 0 && (best < 0 || position < best)) {
                    best = position;
                    bestTerm = term;
                }
            }
            if (best < 0) break;
            wrapper.append(document.createTextNode(text.slice(cursor, best)));
            const mark = document.createElement('mark');
            mark.textContent = text.slice(best, best + bestTerm.length);
            wrapper.append(mark);
            cursor = best + bestTerm.length;
        }
        wrapper.append(document.createTextNode(text.slice(cursor)));
        return wrapper;
    }

    function docLink(doc) {
        const id = String(doc.id || '').replace(/^doc:/, '');
        if (/^[0-9a-f-]{36}$/i.test(id)) {
            return '/workspace?id=' + id + '&version=' + doc.version;
        }
        return '/workspace/documents';
    }

    function fragmentCard(item, query) {
        const card = document.createElement('article');
        card.className = 'fragment';
        const header = document.createElement('header');
        const link = document.createElement('a');
        link.href = docLink(item.doc);
        link.textContent = item.title || item.source || 'Источник';
        header.append(link);
        const meta = document.createElement('small');
        const parts = [item.source, item.section, item.page != null ? 'стр. ' + item.page : null,
            item.rerankScore != null ? 'реранк ' + item.rerankScore.toFixed(2) : 'без реранка'].filter(Boolean);
        meta.textContent = parts.join(' · ');
        header.append(meta);
        card.append(header);
        card.append(highlight(item.text || '', query));
        return card;
    }

    function plainFragment(source) {
        const card = document.createElement('article');
        card.className = 'fragment';
        const header = document.createElement('header');
        const link = document.createElement('a');
        link.href = docLink(source.doc);
        link.textContent = source.title || source.source || 'Источник';
        header.append(link);
        const meta = document.createElement('small');
        meta.textContent = [source.source, source.section, source.page != null ? 'стр. ' + source.page : null]
            .filter(Boolean).join(' · ');
        header.append(meta);
        card.append(header);
        return card;
    }

    function initializeDocuments() {
        const page = find('#documents-page');
        if (!page) return;
        const upload = find('#document-upload');
        const status = page.querySelector('.doc-status');
        if (upload) upload.onsubmit = async event => {
            event.preventDefault();
            const button = upload.querySelector('button');
            button.disabled = true;
            status.textContent = 'Загружаем файл…';
            try {
                const data = new FormData(upload);
                const previous = data.get('previous');
                if (!previous) data.delete('previous');
                const response = await fetch('/api/documents', {method: 'POST', body: data});
                if (!response.ok) throw Error(await errorText(response, 'Не удалось загрузить документ.'));
                const view = await response.json();
                status.textContent = 'Документ сохранён, состояние: ' + (view.state?.state || 'queued');
                upload.reset();
                setTimeout(() => navigate(new URL('/workspace/documents', location.origin), true), 500);
            } catch (e) {
                status.textContent = e.message || 'Не удалось загрузить документ.';
                button.disabled = false;
            }
        };
        page.querySelectorAll('.doc-reindex').forEach(button => button.onclick = async () => {
            const card = button.closest('.document-card');
            button.disabled = true;
            try {
                const response = await fetch('/api/documents/' + card.dataset.id + '/' + card.dataset.version + '/index', {method: 'POST'});
                if (!response.ok) throw Error(await errorText(response, 'Не удалось запустить индексацию.'));
                navigate(new URL('/workspace/documents', location.origin), true);
            } catch (e) {
                card.querySelector('.doc-state').textContent = e.message;
                button.disabled = false;
            }
        });
        page.querySelectorAll('.doc-exclude').forEach(button => button.onclick = async () => {
            const card = button.closest('.document-card');
            button.disabled = true;
            try {
                const response = await fetch('/api/documents/' + card.dataset.id + '/' + card.dataset.version + '/index', {method: 'DELETE'});
                if (!response.ok) throw Error(await errorText(response, 'Не удалось исключить документ.'));
                navigate(new URL('/workspace/documents', location.origin), true);
            } catch (e) {
                card.querySelector('.doc-state').textContent = e.message;
                button.disabled = false;
            }
        });
        page.querySelectorAll('.document-card[data-active=true]').forEach(card => {
            const timer = setInterval(async () => {
                if (!card.isConnected) { clearInterval(timer); return; }
                try {
                    const response = await fetch('/api/documents/' + card.dataset.id + '/' + card.dataset.version);
                    if (!response.ok) return;
                    const view = await response.json();
                    const state = view.state?.state || 'pending';
                    const error = view.state?.error ? ' — ' + view.state.error : '';
                    card.querySelector('.doc-state').textContent = 'Состояние индексации: ' + state + error;
                    if (!['queued', 'ingesting'].includes(state)) {
                        clearInterval(timer);
                        card.dataset.active = 'false';
                        if (state === 'indexed' || state === 'error') card.dataset.state = state;
                    }
                } catch { /* Следующая попытка опроса */ }
            }, 2000);
            timers.push(timer);
        });
    }

    function initializeKnowledge() {
        const page = find('#knowledge-page');
        if (!page) return;
        const searchForm = find('#semantic-search');
        const results = find('#search-results');
        const status = searchForm.querySelector('.knowledge-status');
        searchForm.onsubmit = async event => {
            event.preventDefault();
            controller?.abort();
            controller = new AbortController();
            const button = searchForm.querySelector('button');
            button.disabled = true;
            status.textContent = 'Ищем…';
            results.replaceChildren();
            const fields = new FormData(searchForm);
            const query = String(fields.get('query') || '').trim();
            const contextRaw = fields.get('context');
            try {
                const response = await fetch('/api/rag/search', {
                    method: 'POST', headers: jsonHeaders, signal: controller.signal,
                    body: JSON.stringify({
                        query, topK: 6, rerank: true,
                        context: contextRaw ? JSON.parse(contextRaw) : null
                    })
                });
                if (!response.ok) throw Error(await errorText(response, 'Смысловой поиск недоступен. Прежний поиск по объектам работает.'));
                const data = await response.json();
                if (!data.hits?.length) {
                    status.textContent = data.warning === 'reranker_unavailable'
                        ? 'Ничего не найдено (реранкер недоступен, использовано ранжирование RRF).'
                        : 'Ничего не найдено.';
                } else {
                    status.textContent = 'Найдено фрагментов: ' + data.hits.length +
                        (data.warning === 'reranker_unavailable' ? ' · реранкер недоступен, ранжирование RRF' : '');
                    results.replaceChildren(...data.hits.map(hit => fragmentCard(hit, query)));
                }
            } catch (e) {
                if (e.name === 'AbortError') return;
                status.textContent = e.message || 'Смысловой поиск недоступен.';
            } finally {
                button.disabled = false;
            }
        };

        const runForm = find('#rag-run');
        const runStatus = runForm.querySelector('.knowledge-status');
        const answerBox = find('#run-answer');
        const sourcesBox = find('#run-sources');
        const citationsBox = find('#run-citations');
        const linksBox = find('#run-links');
        runForm.onsubmit = async event => {
            event.preventDefault();
            runController?.abort();
            runController = new AbortController();
            const button = runForm.querySelector('button');
            button.disabled = true;
            runStatus.textContent = 'Готовим ответ…';
            answerBox.textContent = '';
            sourcesBox.replaceChildren();
            citationsBox.replaceChildren();
            linksBox.replaceChildren();
            const fields = new FormData(runForm);
            try {
                const response = await fetch('/api/rag/runs', {
                    method: 'POST', headers: jsonHeaders, signal: runController.signal,
                    body: JSON.stringify({
                        problem: JSON.parse(fields.get('problem')),
                        context: JSON.parse(fields.get('context')),
                        mode: fields.get('mode'), topK: 6
                    })
                });
                if (!response.ok) throw Error(await errorText(response, 'Не удалось выполнить RAG-запуск.'));
                const reader = response.body.getReader();
                const decoder = new TextDecoder();
                let buffer = '';
                let finished = false;
                while (!finished) {
                    const {value, done} = await reader.read();
                    if (done) break;
                    buffer += decoder.decode(value, {stream: true});
                    const lines = buffer.split('\n');
                    buffer = lines.pop();
                    for (const line of lines) {
                        if (!line.trim()) continue;
                        const item = JSON.parse(line);
                        if (item.type === 'sources') {
                            runStatus.textContent = 'Источников: ' + (item.sources?.length || 0) + '. Генерируем ответ…';
                            sourcesBox.replaceChildren(...(item.sources || []).map(plainFragment));
                        } else if (item.type === 'token') {
                            answerBox.textContent += item.text || '';
                        } else if (item.type === 'done') {
                            finished = true;
                            runStatus.textContent = 'Ответ сохранён как результат исследования.';
                            const resultLink = document.createElement('a');
                            resultLink.href = '/workspace?id=' + item.result.id + '&version=' + item.result.version;
                            resultLink.textContent = 'Открыть результат →';
                            linksBox.append(resultLink);
                            const runLink = document.createElement('a');
                            runLink.href = '/workspace?id=' + item.run.id + '&version=' + item.run.version;
                            runLink.textContent = 'Запуск и параметры';
                            linksBox.append(' · ', runLink);
                            for (const citation of item.citations || []) {
                                const block = document.createElement('p');
                                const link = document.createElement('a');
                                link.href = docLink(citation.doc);
                                link.textContent = '[' + citation.n + '] ' + (citation.title || citation.source);
                                block.append(link, ' · ' + (citation.section || '') +
                                    (citation.page != null ? ' · стр. ' + citation.page : '') +
                                    (citation.rerankScore != null ? ' · реранк ' + citation.rerankScore.toFixed(2) : ''));
                                citationsBox.append(block);
                            }
                        } else if (item.type === 'error') {
                            finished = true;
                            let suffix = '';
                            if (item.run) {
                                const link = document.createElement('a');
                                link.href = '/workspace?id=' + item.run.id + '&version=' + item.run.version;
                                link.textContent = 'Открыть запуск со сбоем →';
                                linksBox.replaceChildren(link);
                                suffix = ' Запуск сохранён как технический сбой.';
                            }
                            runStatus.textContent = (item.message || 'Ошибка RAG') + suffix;
                        }
                    }
                }
            } catch (e) {
                if (e.name !== 'AbortError') runStatus.textContent = e.message || 'Не удалось выполнить RAG-запуск.';
            } finally {
                button.disabled = false;
            }
        };
    }

    window.initializeKnowledge = () => {
        clearTimers();
        controller?.abort();
        runController?.abort();
        initializeDocuments();
        initializeKnowledge();
    };
    if (typeof find === 'function') window.initializeKnowledge();
})();
