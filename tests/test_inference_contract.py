"""Исполняемые примеры inference-v1 после проверки входных фактов узлом."""

from copy import deepcopy
from decimal import Decimal
import json
from pathlib import Path
import unittest


DOCS = Path(__file__).resolve().parents[1] / "docs"
CONTRACT = (DOCS / "rag/inference.md").read_text(encoding="utf-8")
REQUEST, RESPONSE = [json.loads(part.split("```")[0], parse_float=Decimal)
                     for part in CONTRACT.split("```json\n")[1:]]


def unique_object(pairs):
    result = dict(pairs)
    if len(result) != len(pairs):
        raise ValueError("Повтор поля")
    return result


def reject_constant(value):
    raise ValueError("Недопустимое число")


def expected(request):
    goal = request["goal"]
    a, c = goal["subject"], goal["object"]
    facts = [(f["n"], f["atom"]) for f in request["facts"]]
    result = dict(status="insufficient_data", rule=None, premises=[],
                  conclusion=None, statement=None, geojson=None)
    chains = []
    for i, x in facts:
        for j, y in facts:
            if i < j and x == {**y, "value": not y["value"]}:
                return dict(result, status="conflict", premises=[i, j])
            b = x["object"]
            if (len({a, b, c}) == 3 and x == {**goal, "object": b}
                    and y == {**goal, "subject": b}):
                chains.append([i, j])
    if not chains:
        return result
    pair = min(chains)
    for k, atom in facts:
        if atom == {**goal, "value": False}:
            return dict(result, status="conflict", premises=pair + [k])
    return dict(status="derived", rule="inside-transitive-v1", premises=pair, conclusion=goal,
                statement=f"Объект {a} находится строго внутри объекта {c}.", geojson=request["map"])


def validate(content, request):
    if len(content.encode("utf-8")) > 16384:
        raise ValueError("Слишком длинный ответ")
    data = json.loads(content, object_pairs_hook=unique_object, parse_float=Decimal,
                      parse_constant=reject_constant)
    # В Python True == 1. Сравнение должно различать числа и логические значения.
    def same(x, y):
        if type(y) is dict:
            return type(x) is dict and x.keys() == y.keys() and all(same(x[k], y[k]) for k in y)
        if type(y) is list:
            return type(x) is list and len(x) == len(y) and all(map(same, x, y))
        if type(y) in (int, Decimal):
            return type(x) in (int, Decimal) and x == y
        return type(x) is type(y) and x == y

    if not same(data, expected(request)) or any(type(n) is not int for n in data["premises"]):
        raise ValueError("Вывод не воспроизводится")
    return data


class InferenceContractTests(unittest.TestCase):
    def setUp(self):
        self.request = deepcopy(REQUEST)
        self.facts = self.request["facts"]
        self.content = CONTRACT.split("```json\n")[2].split("```")[0]

    def test_documented_proof(self):
        self.assertEqual(RESPONSE, validate(self.content, self.request))
        self.request["map"] = None
        self.assertEqual("derived", validate(json.dumps(dict(RESPONSE, geojson=None)), self.request)["status"])
        with self.assertRaises(ValueError):
            validate(self.content, self.request)

    def test_intersection_or_different_object_cannot_prove_inclusion(self):
        for change in [{"predicate": "intersects"}, {"subject": "P9"}, {"value": False}]:
            self.facts[1]["atom"] = dict(REQUEST["facts"][1]["atom"], **change)
            self.assertEqual("insufficient_data", expected(self.request)["status"])
            with self.assertRaises(ValueError):
                validate(self.content, self.request)

    def test_contradictions(self):
        self.facts.append(dict(n=3, atom=dict(REQUEST["goal"], value=False)))
        conflict = dict(status="conflict", premises=[1, 2, 3], rule=None,
                        statement=None, conclusion=None, geojson=None)
        self.assertEqual(conflict, validate(json.dumps(conflict), self.request))
        with self.assertRaises(ValueError):
            validate(self.content, self.request)
        self.facts.append(dict(n=4, atom=dict(self.facts[0]["atom"], value=False)))
        self.assertEqual(dict(conflict, premises=[1, 4]), expected(self.request))

    def test_reject_modified_response(self):
        for old, new in [
            ("37.6", "37.600000000000001"), ("37.6,55.7", "55.7,37.6"),
            ('"properties":{}', '"properties":{"link":"x"}'), ("Z3.", "Z3. Строить нельзя."),
            ("[1,2]", "[2,1]"), ("[1,2]", "[true,2]"), ("[1,2]", "[1.0,2]"),
            ("[1,2]", "[1,3]"), ('"status"', '"status":"derived","status"'),
            ("inside-transitive-v1", "unknown"), ('"value":true', '"value":1'),
        ]:
            with self.subTest(change=new), self.assertRaises(ValueError):
                validate(self.content.replace(old, new), self.request)
        with self.assertRaises(ValueError):
            validate(self.content + " лишний текст", self.request)
