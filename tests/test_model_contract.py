"""Исполняемые примеры проекта selection-v1. Вызов модели не требуется."""

import json
from pathlib import Path
import unittest


DOCS = Path(__file__).resolve().parents[1] / "docs"
CONTRACT = (DOCS / "rag/model-contract.md").read_text(encoding="utf-8")
REQUEST, RESPONSE = [part.split("\n", 1)[0] for part in CONTRACT.split("```json\n")[1:]]
LIMITS = {"answered": (1, 3), "partial": (1, 3), "conflict": (2, 3), "insufficient_data": (0, 0)}


def unique_object(pairs):
    result = dict(pairs)
    if len(result) != len(pairs):
        raise ValueError("Повтор поля")
    return result


def parse_selection(content, sources):
    """Эталон проверки message.content для уже сформированного массива sources."""
    if len(content.encode("utf-8")) > 512:
        raise ValueError("Превышен размер ответа")
    data = json.loads(content, object_pairs_hook=unique_object)
    if not isinstance(data, dict) or data.keys() != {"status", "selected"}:
        raise ValueError("Неверный набор полей")
    status, numbers = data["status"], data["selected"]
    if not isinstance(status, str) or status not in LIMITS or not isinstance(numbers, list):
        raise ValueError("Неверный статус или тип списка")
    low, high = LIMITS[status]
    if not low <= len(numbers) <= high:
        raise ValueError("Число ссылок не соответствует статусу")
    previous = 0
    for number in numbers:
        if type(number) is not int or not previous < number <= len(sources):
            raise ValueError("Недопустимый номер")
        previous = number
    return status, [sources[n - 1] for n in numbers]


class ModelContractTests(unittest.TestCase):
    def test_documented_exchange(self):
        sources = json.loads(REQUEST)["sources"]
        self.assertEqual([1, 2], [item["n"] for item in sources])
        self.assertEqual(("answered", [sources[1]]), parse_selection(RESPONSE, sources))
        self.assertIn("50 м", sources[1]["text"])
        for status, numbers in [("conflict", [1, 2]), ("partial", [1]), ("insufficient_data", [])]:
            content = json.dumps({"status": status, "selected": numbers})
            self.assertEqual((status, [sources[n - 1] for n in numbers]), parse_selection(content, sources))

    def test_reject_entire_response(self):
        sources = json.loads(REQUEST)["sources"]
        for invalid in [
            "", "null", RESPONSE + " пояснение", RESPONSE + RESPONSE, RESPONSE[:-1],
            " " * 512 + RESPONSE, RESPONSE.replace("{", '{"extra":0,'),
            RESPONSE.replace("{", '{"status":"partial",'), RESPONSE.replace("answered", "unknown"),
            RESPONSE.replace("answered", "insufficient_data"), RESPONSE.replace("answered", "conflict"),
            *(RESPONSE.replace("[2]", value) for value in [
                "[]", "[0]", "[3]", "[2,1]", "[2,2]", "[true]", '["1"]', "[1.0]", "[1e0]", "null"
            ]),
        ]:
            with self.subTest(content=invalid), self.assertRaises(ValueError):
                parse_selection(invalid, sources)

    def test_schema_fields(self):
        for kind, example in [("request", REQUEST), ("response", RESPONSE)]:
            path = DOCS / "schemas" / f"selection-{kind}-v1.schema.json"
            schema = json.loads(path.read_text(encoding="utf-8"))
            self.assertFalse(schema["additionalProperties"])
            self.assertEqual(set(schema["required"]), set(json.loads(example)))
            self.assertEqual(set(schema["properties"]), set(schema["required"]))
        self.assertEqual(set(LIMITS), set(schema["properties"]["status"]["enum"]))
