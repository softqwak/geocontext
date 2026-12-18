namespace GeoContext;

/// <summary>Хранилище локальных версий с сериализацией конкурирующих записей.</summary>
public interface IResearchStore
{
    /// <summary>Выбирает только версии владельца.</summary>
    Revision[] Read(string owner);

    /// <summary>Под одной транзакцией читает историю, проверяет и добавляет версии.</summary>
    Revision[] Append(string owner, Func<Notebook, Revision[]> prepare);
}

/// <summary>Операции рабочего пространства от имени проверенной сессии.</summary>
public sealed class ResearchService(IResearchStore store)
{
    /// <summary>Перечисляет историю владельца.</summary>
    public Revision[] List(Ticket session) => store.Read(session.Subject);

    /// <summary>Читает версию без замены её более поздней.</summary>
    public Revision? Get(Ticket session, Address key) => new Notebook(session.Subject, List(session)).Find(key);

    /// <summary>Сохраняет новые версии вместе с происхождением.</summary>
    public Revision[] Create(Ticket session, Proposal proposal) =>
        store.Append(session.Subject, book => book.Prepare(proposal));

    /// <summary>Открывает кабинет, добавляя учебный набор один раз для каждого владельца.</summary>
    public Revision[] Workspace(Ticket session)
    {
        var rows = List(session);
        string?[] lessons = [null, "route", "sensor"];
        if (lessons.All(id => rows.Any(row => row.Example && row.Lesson == id))) return rows;
        // Повторная проверка под блокировкой сохраняет адреса старых примеров при обновлении.
        store.Append(session.Subject, book => lessons.Where(id => !book.HasLesson(id))
            .SelectMany(id => Example(session.Subject, id)).ToArray());
        return List(session);
    }

    private static Revision[] Example(string owner, string? lesson)
    {
        var rows = new List<Revision>();
        Address Add(Proposal proposal)
        {
            rows.AddRange(new Notebook(owner, rows).Prepare(proposal));
            return rows[^1].Key;
        }

        if (lesson == "route")
        {
            var map = Add(new("data", "Схема острова · от причала до маяка 1 800 м по тропе."));
            var schedule = Add(new("data", "Условия экскурсии · высадка в 10:00, сбор у причала в 11:00. Скорость группы 80 м/мин без остановок."));
            var trip = Add(new("context", "Остров · тропа и расписание катера", [map, schedule]));
            var goal = Add(new("problem", "Сколько времени останется у маяка до возвращения к катеру?"));
            var walk = Add(new("problem", "Сколько минут займёт путь туда и обратно?"));
            var window = Add(new("problem", "Сколько минут есть между высадкой и сбором?"));
            var travel = Add(new("run", "На дорогу уйдёт 45 минут.", Question: new(walk, trip),
                Method: "Расчёт времени пути", MethodVersion: "1", Parameters: "2 × 1 800 м / 80 м в минуту"));
            var duration = Add(new("run", "На острове есть 60 минут.", Question: new(window, trip),
                Method: "Разность времени", MethodVersion: "1", Parameters: "11:00 − 10:00"));
            var summary = Add(new("context", "Остров · время на острове и в пути", [duration, travel]));
            Add(new("run", "На осмотр маяка остаётся 15 минут.", Question: new(goal, summary),
                Method: "Вычитание времени пути", MethodVersion: "1", Parameters: "60 − 45 минут"));
            Add(new("group", "Экскурсия к маяку", rows.Where(r => r.Execution != null).Select(r => r.Key).ToArray(),
                Question: new(goal, trip)));
        }
        else if (lesson == "sensor")
        {
            var source = Add(new("data", "Архив наблюдений за рекой · отметки 120, 132 и 128 см за 1–3 мая."));
            var river = Add(new("context", "Река · три майских замера", [source]));
            var peak = Add(new("problem", "В какой день уровень реки был максимальным?"));
            var question = new Question(peak, river);
            Add(new("run", Question: question, Method: "Поиск максимума", MethodVersion: "1",
                Failure: "Учебный сбой чтения архива. Результат не создан."));
            Add(new("run", "Максимум 132 см зафиксирован 2 мая.", Question: question,
                Method: "Поиск максимума", MethodVersion: "1"));
        }
        else
        {
            var path = Add(new("data", "План парка «Сосны» · учебные данные. Дорожка вдоль берега идёт от отметки 20 м до 80 м."));
            var work = Add(new("data", "План ремонта · учебные данные. С 10 по 12 июня закрыт отрезок берега от 65 м до 95 м."));
            var context = Add(new("context", "Парк «Сосны» · планы прогулки и ремонта", [path, work]));
            var problem = Add(new("problem", "Какую часть дорожки нужно обойти 11 июня?"));
            var result = Add(new("run", "Общая часть от 65 до 80 м. Длина перекрытия 80 − 65 = 15 м.",
                Question: new(problem, context), Method: "Учебный пример · ручное сравнение интервалов",
                MethodVersion: "1", Parameters: "11 июня, единое начало отсчёта вдоль берега"));
            Add(new("claim", "Парк «Сосны» · 11 июня последние 15 м дорожки закрыты на ремонт.", [result]));
        }
        return rows.Select(row => row with { Example = true, Lesson = lesson }).ToArray();
    }
}
