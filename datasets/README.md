# Реальные тестовые наборы GeoContext

Наборы для проверки связки пространственного анализа и RAG. Оригиналы скачиваются в `.local/datasets/` (вне Git), чтобы не раздувать историю репозитория и не смешивать лицензии источников с MIT. Контрольные суммы относятся к снимкам от 25.12.2026, а не гарантируют неизменность содержимого по URL. При изменении SHA-256 сохраняйте новый снимок отдельно.

## 1. Fulbourn (Англия)

Каталог локальных файлов: `.local/datasets/fulbourn/`.

| Файл | Источник | Размер, байт | SHA-256 |
| --- | --- | ---: | --- |
| `fulbourn-44012595.json` | [Planning Data, запись 44012595](https://www.planning.data.gov.uk/entity/44012595.json) | 10784 | `4ff57c65471ca23a29f6b1475c472f9ceadeaa102ac6d43aa5160f1a947a9aa0a` |
| `fulbourn-conservation-area-appraisal-2021.pdf` | [Принятый отчёт совета, сентябрь 2021](https://www.greatercambridgeplanning.org/media/iibbrx5t/fulbourn-conservation-area-appraisal-2021.pdf) | 3505956 | `44e0ff1ec246c2bc2a0dcc49c6ccf58a68d9861e814ec2642da5f29bc78d1ac6` |

Геометрия хранится в поле `geometry` в WKT (долгота, широта). Тестовый отрезок, не реальный проект: `LINESTRING (0.220488 52.186, 0.220488 52.187)`. Ожидается одно пересечение границы. Отдельно в §4.5.2 на странице 16 отчёта обсуждается вид на поля к северу от Barleyfields. Не выводить из этого, что отрезок пересекает коридор обзора или что работы допустимы.

В [карточке связанного документа](https://www.planning.data.gov.uk/entity/6314550) ссылка ведёт на карту, а не текст отчёта. Хранить редакцию текста и геометрии отдельно, не подменять дату документа датой записи реестра.

## 2. Сестрорецкое болото (Санкт-Петербург)

Каталог: `.local/datasets/sestroretsk/`.

| Файл | Источник | Размер, байт | SHA-256 |
| --- | --- | ---: | --- |
| `sestroretsk-osm-overpass.json` | [Целевая выборка OSM через Overpass](https://maps.mail.ru/osm/tools/overpass/api/interpreter?data=%5Bout%3Ajson%5D%5Btimeout%3A60%5D%3B(nwr%5B%22boundary%22%3D%22protected_area%22%5D(60.045%2C29.9%2C60.16%2C30.13)%3Bnwr%5B%22leisure%22%3D%22nature_reserve%22%5D(60.045%2C29.9%2C60.16%2C30.13)%3Bwr%5B%22natural%22%3D%22water%22%5D(60.045%2C29.9%2C60.16%2C30.13)%3Bwr%5B%22natural%22%3D%22wetland%22%5D(60.045%2C29.9%2C60.16%2C30.13)%3Bwr%5B%22waterway%22%3D%22river%22%5D(60.045%2C29.9%2C60.16%2C30.13)%3B)%3Bout%20geom%3B) | 1955671 | `cfb7c17fd21e3c8bb96c8a7339492967a49ecafa70e9fdc1b3259a843535cb60` |
| `decree-169-2011-ed-2021.pdf` | [Постановление № 169 (ред. 23.07.2021)](https://oopt.spb.ru/wp-content/uploads/2025/02/%D0%9F%D0%BE%D1%81%D1%82%D0%B0%D0%BD%D0%BE%D0%B2%D0%BB%D0%B5%D0%BD%D0%B8%D0%B5-%D0%9F%D1%80%D0%B0%D0%B2%D0%B8%D1%82%D0%B5%D0%BB%D1%8C%D1%81%D1%82%D0%B2%D0%B0-%D0%A1%D0%B0%D0%BD%D0%BA%D1%82-%D0%9F%D0%B5%D1%82%D0%B5%D1%80%D0%B1%D1%83%D1%80%D0%B3%D0%B0-%D0%BE%D1%82-15_02_2011-N169.pdf) | 3530763 | `a1c9239f580a2c2550a6e407e666a1c7c85099c4db07ce483cf859ea5047d2d6` |
| `decree-528-2021.pdf` | [Постановление № 528 от 23.07.2021 с приложениями](https://oopt.spb.ru/wp-content/uploads/2021/07/%D0%9F%D0%BE%D1%81%D1%82%D0%B0%D0%BD%D0%BE%D0%B2%D0%BB%D0%B5%D0%BD%D0%B8%D0%B5_%D0%9F%D1%80%D0%B0%D0%B2%D0%B8%D1%82%D0%B5%D0%BB%D1%8C%D1%81%D1%82%D0%B2%D0%B0_%D0%A1%D0%9F%D0%B1_528_%D0%BE%D1%82_23.07.2021.pdf) | 5501520 | `4af488f8fafa4b9755cbe17401181d2a12a5d9968ef324fded0248279ea08b11` |
| `reserve-description.html` | [Карточка Дирекции ООПТ](https://oopt.spb.ru/protected_area/sestroretzkoye-boloto/) | 111083 | `98426d45548b1cf37b3e2c686618cb9bb5f033e2ffdddc45e2226d7d80e3c14f` |

OSM: © OpenStreetMap contributors, [ODbL](https://www.openstreetmap.org/copyright). Выборка содержит 363 объекта, включая заказник (relation 2965067) и водохранилище Сестрорецкий Разлив (relation 1115676); `timestamp_osm_base`: 2026-12-25T08:59:51Z. Сохранены исходные отношения и геометрии, это JSON Overpass, не GeoJSON. При сборке полигонов учитывайте роли членов отношений. Не используйте [городской PBF BBBike](https://download.bbbike.org/osm/bbbike/SanktPetersburg/) для этого сценария: [его область](https://download.bbbike.org/osm/bbbike/SanktPetersburg/SanktPetersburg.poly) не покрывает заказник. При необходимости другого формата — [BBBike Extract](https://extract.bbbike.org/) и область выборки запад 29.9, юг 60.045, восток 30.13, север 60.16 (WGS 84, градусы).

Официальные границы: приложение к №169 в редакции 2021, §2.2, содержит 594 характерные точки внешнего контура и повтор первой точки для замыкания. Координаты в **МСК-64 г. Ленинграда, метры**, не WGS 84. Извлечённый локальный `boundary-msk64.csv` (595 строк данных, 13694 байт, SHA-256 `0a20ad550f18f12b9eb978466fe00ddd002ea7e5dafb5e3991902e89f64abd35`) сохраняет исходные столбцы X, Y и их точность; вычисленная плоская площадь 18772963.2005 м² соответствует указанной в документе 18772963 м². Для наложения на OSM потребуется отдельно подтверждённое преобразование системы координат. Официальную границу нельзя заменять геометрией OSM.

Исследовательский вопрос: какая часть Сестрорецкого Разлива входит в заказник и почему она важна для перелётных птиц? Проверка текста: карточка Дирекции описывает северную часть водохранилища и роль мелководий во время миграций. Проверка геометрии: пересечь подтверждённую границу и полигон водохранилища после приведения к одной системе координат. Площадь пересечения ещё не рассчитана в GeoContext.

## Загрузка

Сохраните файлы по прямым ссылкам в соответствующие папки из таблиц, используя указанные имена. Не перезаписывайте сохранённый снимок новой выгрузкой. Overpass — разовый запрос, не постоянный источник в приложении; если сервер недоступен, выполните тот же запрос позднее (или в другом совместимом публичном экземпляре).

```overpass
[out:json][timeout:60];(nwr["boundary"="protected_area"](60.045,29.9,60.16,30.13);nwr["leisure"="nature_reserve"](60.045,29.9,60.16,30.13);wr["natural"="water"](60.045,29.9,60.16,30.13);wr["natural"="wetland"](60.045,29.9,60.16,30.13);wr["waterway"="river"](60.045,29.9,60.16,30.13););out geom;
```

Для воспроизведения CSV установите Poppler (`pdftotext`) и Python 3; выполните из корня репозитория:

```python
import csv
import pathlib
import re
import subprocess

folder = pathlib.Path(".local/datasets/sestroretsk")
pdf = folder / "decree-169-2011-ed-2021.pdf"
text = subprocess.run(
    ["pdftotext", "-layout", "-enc", "UTF-8", str(pdf), "-"],
    capture_output=True, check=True,
).stdout.decode("utf-8")
rows = re.findall(r"^\s*(\d{1,4})\s+(\d{5,6},\d{2})\s+(\d{5,6},\d{2})\s+.*$", text, re.M)
assert [int(a) for a, b, c in rows] == list(range(1, 595)) + [1]
assert rows[0] == rows[-1]
with (folder / "boundary-msk64.csv").open("x", encoding="utf-8", newline="") as f:
    writer = csv.writer(f, lineterminator="\n")
    writer.writerow(["point_number", "x_msk64_m", "y_msk64_m"])
    writer.writerows((a, b.replace(",", "."), c.replace(",", ".")) for a, b, c in rows)
```

Все примеры учебные. Не использовать как правовое заключение или подтверждение актуальности границ; для практического решения сверяйте редакции и сведения уполномоченных органов. Оригиналы документов остаются у их издателей; лицензии и разрешения на их публичное распространение проверяются отдельно.
