"""Compile the CN Live2D configuration. No user or model data is sent."""
import json
import hashlib
from collections import Counter
import math
import os
from pathlib import Path
import re
import sys
import tempfile
import urllib.request
import argparse

BASE = "https://raw.githubusercontent.com/AzurLaneTools/AzurLaneData/main/CN/ShareCfg/"
LIMIT = 32 * 1024 * 1024
LUA_REPOSITORY = "https://api.github.com/repos/AzurLaneTools/AzurLaneLuaScripts/commits/main"
LUA_REFS = "https://github.com/AzurLaneTools/AzurLaneLuaScripts.git/info/refs?service=git-upload-pack"
LUA_BASE = "https://raw.githubusercontent.com/AzurLaneTools/AzurLaneLuaScripts/{}/CN/"
LUA_PATHS = {"ship_skin_template": "sharecfgdata/ship_skin_template.lua",
             "ship_l2d": "sharecfg/ship_l2d.lua"}


class LuaLiterals:
    """A bounded literal reader. It never evaluates expressions or invokes Lua."""
    numeric = re.compile(r"-?(?:\d+\.?\d*|\.\d+)(?:[eE][-+]?\d+)?")
    identifier = re.compile(r"[A-Za-z_][A-Za-z_0-9]*")
    long_open = re.compile(r"\[(=*)\[")

    def __init__(self, source):
        self.source, self.at, self.depth = source, 0, 0

    def fail(self, message):
        raise ValueError("Lua literal: %s at %d" % (message, self.at))

    def long_string(self):
        opening = self.long_open.match(self.source, self.at)
        if not opening:
            self.fail("expected long string")
        start = opening.end()
        closing = "]" + opening[1] + "]"
        end = self.source.find(closing, start)
        if end < 0:
            self.fail("unterminated long string")
        self.at = end + len(closing)
        value = self.source[start:end]
        return re.sub(r"^\r?\n", "", value, count=1)

    def space(self):
        while self.at < len(self.source):
            if self.source[self.at].isspace():
                self.at += 1
            elif self.source.startswith("--", self.at):
                self.at += 2
                if self.long_open.match(self.source, self.at):
                    self.long_string()
                else:
                    end = self.source.find("\n", self.at)
                    self.at = len(self.source) if end < 0 else end + 1
            else:
                break

    def string(self):
        quote = self.source[self.at]
        self.at += 1
        chunks = []
        escapes = {"a": "\a", "b": "\b", "f": "\f", "n": "\n", "r": "\r", "t": "\t", "v": "\v",
                   "\\": "\\", "'": "'", '"': '"'}
        while self.at < len(self.source):
            char = self.source[self.at]
            self.at += 1
            if char == quote:
                return "".join(chunks)
            if char in "\r\n":
                self.fail("newline in quoted string")
            if char != "\\":
                chunks.append(char)
                continue
            if self.at >= len(self.source):
                break
            char = self.source[self.at]
            self.at += 1
            if char in escapes:
                chunks.append(escapes[char])
            elif char.isascii() and char.isdigit():
                digits = char
                while len(digits) < 3 and self.at < len(self.source) and self.source[self.at] in "0123456789":
                    digits += self.source[self.at]
                    self.at += 1
                if int(digits) > 255:
                    self.fail("invalid byte escape")
                chunks.append(chr(int(digits)))
            elif char == "x":
                digits = self.source[self.at:self.at + 2]
                if not re.fullmatch(r"[0-9a-fA-F]{2}", digits):
                    self.fail("invalid hex escape")
                self.at += 2
                chunks.append(chr(int(digits, 16)))
            elif char == "z":
                while self.at < len(self.source) and self.source[self.at].isspace():
                    self.at += 1
            elif char in "\r\n":
                if char == "\r" and self.source[self.at:self.at + 1] == "\n":
                    self.at += 1
                chunks.append("\n")
            else:
                self.fail("unsupported string escape")
        self.fail("unterminated string")

    def value(self):
        self.space()
        if self.at >= len(self.source):
            self.fail("missing value")
        char = self.source[self.at]
        if char == "{":
            return self.table()
        if char in "\"'":
            return self.string()
        if self.long_open.match(self.source, self.at):
            return self.long_string()
        word = self.identifier.match(self.source, self.at)
        if word and word[0] in ("true", "false", "nil"):
            self.at = word.end()
            return {"true": True, "false": False, "nil": None}[word[0]]
        numeric = self.numeric.match(self.source, self.at)
        if numeric:
            self.at = numeric.end()
            value = float(numeric[0]) if any(c in numeric[0] for c in ".eE") else int(numeric[0])
            if not math.isfinite(value):
                self.fail("nonfinite number")
            return value
        self.fail("only literals are accepted")

    def expect(self, token):
        self.space()
        if self.source[self.at:self.at + len(token)] != token:
            self.fail("expected " + token)
        self.at += len(token)

    def table(self):
        self.depth += 1
        if self.depth > 64:
            self.fail("table nesting limit")
        self.at += 1
        positional, keyed = [], {}
        while True:
            self.space()
            if self.source[self.at:self.at + 1] == "}":
                self.at += 1
                self.depth -= 1
                if not keyed:
                    return positional
                for index, value in enumerate(positional, 1):
                    if str(index) in keyed:
                        self.fail("duplicate table key")
                    keyed[str(index)] = value
                return keyed
            key = None
            name = self.identifier.match(self.source, self.at)
            if name:
                saved = self.at
                self.at = name.end()
                self.space()
                if self.source[self.at:self.at + 1] == "=":
                    key = name[0]
                    self.at += 1
                else:
                    self.at = saved
            elif self.source[self.at:self.at + 1] == "[" and not self.long_open.match(self.source, self.at):
                self.at += 1
                key = self.value()
                if not isinstance(key, str) and type(key) is not int:
                    self.fail("invalid table key")
                key = str(key)
                self.expect("]")
                self.expect("=")
            value = self.value()
            if key is None:
                positional.append(value)
            else:
                # Some upstream skin tables repeat an identical parameter range.
                if key in keyed and keyed[key] != value:
                    self.fail("duplicate table key")
                keyed[key] = value
            self.space()
            separator = self.source[self.at:self.at + 1]
            if separator in (",", ";"):
                self.at += 1
            elif separator != "}":
                self.fail("expected table separator")


def parse_lua_records(source, name):
    """Read assignments even inside the upstream function wrappers; skip all code."""
    reader = LuaLiterals(source)
    record = re.compile(r"(?:_G\.)?pg\.base\." + re.escape(name) + r"\[(\d+)\]\s*=\s*")
    declaration = re.compile(r"pg\." + re.escape(name) + r"\.all\s*=\s*")
    records, declared = {}, None
    while reader.at < len(source):
        reader.space()
        match = record.match(source, reader.at)
        listed = declaration.match(source, reader.at)
        if match:
            key = match[1]
            reader.at = match.end()
            value = reader.value()
            if key in records or not isinstance(value, dict) or value.get("id") != int(key):
                reader.fail("duplicate or invalid record")
            # Expressions following a literal must never be accepted as a record.
            reader.space()
            if reader.at < len(source) and source[reader.at] not in ";\r\n" and not (
                    source.startswith("pg.", reader.at) or source.startswith("_G.", reader.at) or
                    source.startswith("end", reader.at)):
                reader.fail("expression after record")
            records[key] = value
        elif listed:
            reader.at = listed.end()
            declared = reader.value()
        elif source[reader.at:reader.at + 1] in ("'", '"'):
            reader.string()
        elif reader.long_open.match(source, reader.at):
            reader.long_string()
        else:
            reader.at += 1
    if not records or declared is not None and (not isinstance(declared, list) or
            set(map(str, declared)) != set(records)):
        raise ValueError("Lua table is empty or incomplete: " + name)
    return records


def read_bytes(source):
    with source:
        data = source.read(LIMIT + 1)
    if len(data) > LIMIT:
        raise ValueError("Configuration exceeds size limit")
    return data


def request(url):
    return urllib.request.urlopen(urllib.request.Request(url, headers={"User-Agent": "AzurLaneL2DUnpacker-Catalog"}), timeout=12)

def read_table(name, local):
    if local:
        source = (local / (name + ".json")).open("rb")
    else:
        source = urllib.request.urlopen(BASE + name + ".json", timeout=12)
    with source:
        data = source.read(LIMIT + 1)
    if len(data) > LIMIT:
        raise ValueError("配置文件过大")
    result = json.loads(data.decode("utf-8-sig"))
    if not isinstance(result, dict):
        raise ValueError("配置文件格式无效")
    return result

def current_revision():
    try:
        revision = json.loads(read_bytes(request(LUA_REPOSITORY)).decode("utf-8"))["sha"]
    except (OSError, ValueError, KeyError, TypeError):
        # Public API quotas can be exhausted even when repository reads work.
        refs = read_bytes(request(LUA_REFS))
        match = re.search(rb"([a-f0-9]{40}) refs/heads/main(?:\x00|\n)", refs)
        if not match:
            raise ValueError("No main branch advertised")
        revision = match[1].decode('ascii')
    if not isinstance(revision, str) or not re.fullmatch(r"[a-fA-F0-9]{40}", revision):
        raise ValueError("Invalid Lua source revision")
    return revision


def load_tables(local=None, inputs=None):
    inputs = {} if inputs is None else inputs

    def parse(name, source, lua=True):
        data = read_bytes(source)
        inputs[name] = hashlib.sha256(data).hexdigest()
        text = data.decode("utf-8-sig")
        return parse_lua_records(text, name) if lua else json.loads(text)

    if local:
        for root in (local / "CN", local, local.parent):
            if all((root / path).is_file() for path in LUA_PATHS.values()):
                return [parse(n, (root / f).open("rb")) for n, f in LUA_PATHS.items()], "Lua local"
        return [parse(n, (local / (n + ".json")).open("rb"), False) for n in LUA_PATHS], "JSON local"
    try:
        revision = current_revision()
        return [parse(n, request(LUA_BASE.format(revision) + f))
                for n, f in LUA_PATHS.items()], "AzurLaneTools/AzurLaneLuaScripts@" + revision
    except (OSError, ValueError, KeyError, TypeError):
        inputs.clear()
        return [parse(n, request(BASE + n + ".json"), False)
                for n in LUA_PATHS], "AzurLaneTools/AzurLaneData@main"


def number(v):
    return type(v) in (float, int) and math.isfinite(v) and abs(v) < 100000

def mapping(v):
    return v if isinstance(v, dict) else {}

def action_names(value):
    if isinstance(value, str):
        value = [value]
    return [name for name in value if isinstance(name, str) and name] if isinstance(value, list) else []


def action_limits(rows):
    limits = []
    for row in rows:
        trigger = mapping(row.get("action_trigger"))
        if trigger.get("type") != 12:
            continue
        name, bounds = trigger.get("parameter"), trigger.get("num")
        blocked = action_names(mapping(row.get("action_trigger_active")).get("ignore"))
        if (isinstance(name, str) and name and blocked and isinstance(bounds, list) and
                len(bounds) == 2 and all(map(number, bounds)) and bounds[0] < bounds[1]):
            limits.append(dict(Parameter=name, Minimum=bounds[0], Maximum=bounds[1], Blocked=blocked))
    return limits


def listener_rule(row):
    listener = mapping(row.get("listener_data"))
    trigger = mapping(row.get("action_trigger"))
    if not listener:
        return None
    result = []
    for op, names, value, *index in listener["change"]:
        if listener["type"] == 3:
            names = [idle_name(i) for i in names]
        result.append(dict(Operation=op, Names=names, Value=value, Index=index[0] if index else 0))
    apply = listener.get("apply", [None, []])
    return dict(Type=listener["type"], Changes=result,
                ApplyIdle=[dict(Min=a, Max=b, Idle=idle_name(i)) for a, b, i in apply[1]],
                Start=row.get("start_value") if number(row.get("start_value")) else 0,
                Mode=row.get("mode") if type(row.get("mode")) is int else 0,
                Smooth=row.get("smooth") if number(row.get("smooth")) and row["smooth"] >= 0 else 0,
                DragDirect=row.get("drag_direct") if type(row.get("drag_direct")) is int else 0,
                RangeAbs=bool(row.get("range_abs")))


def timed_action(row):
    actions = action_names(mapping(row.get("action_trigger")).get("action"))
    if len(actions) != 1:
        return None
    if actions[0] != "idle":
        return actions[0]
    active = mapping(row.get("action_trigger_active"))
    index = active.get("idle")
    if active.get("idle_focus") and type(index) is int and 0 <= index < 1000:
        return "idle" + (str(index) if index else "")
    return None


def action_ranges(rows, automatic=False):
    # DRAG_CLICK_RANGE uses a closed lower bound and an open upper bound.
    branches = []
    for row in rows:
        trigger = row["action_trigger"]
        if automatic:
            gate = trigger.get("parameter_range")
            if not isinstance(gate, list) or len(gate) != 2:
                return None
            name, bounds = gate
        else:
            name = trigger.get("parameter") or row.get("parameter")
            bounds = trigger.get("num")
        action = timed_action(row)
        if (not isinstance(name, str) or not name or not action or
                not isinstance(bounds, list) or len(bounds) != 2 or
                not all(map(number, bounds)) or bounds[0] >= bounds[1]):
            return None
        branch = dict(Parameter=name, Minimum=bounds[0], Maximum=bounds[1], Action=action)
        if automatic:
            index = mapping(row.get("action_trigger_active")).get("idle")
            if type(index) is not int or not 0 <= index < 1000:
                return None
            branch["NextIdle"] = "idle" + (str(index) if index else "")
        branches.append(branch)
    branches.sort(key=lambda b: b["Minimum"])
    for left, right in zip(branches, branches[1:]):
        if left["Parameter"] != right["Parameter"] or left["Maximum"] > right["Minimum"]:
            return None
    return branches


def timed_rules(rows):
    by_drawable = {}
    for row in rows:
        drawable = row.get("draw_able_name")
        if isinstance(drawable, str) and re.fullmatch(r"[A-Za-z0-9_-]{1,96}", drawable):
            by_drawable.setdefault(drawable, []).append(row)
    stages, ambiguous, links = {}, set(), {}
    for drawable, group in by_drawable.items():
        hits = [row for row in group if mapping(row.get("action_trigger")).get("type") == 2]
        timers = [row for row in group if mapping(row.get("action_trigger")).get("type") == 10]
        ranges = [row for row in group if mapping(row.get("action_trigger")).get("type") == 11]
        if len(timers) != 1 or (ranges and hits) or (not ranges and len(hits) != 1):
            continue
        timer = timers[0]["action_trigger"]
        follow = timed_action(timers[0])
        branches = action_ranges(ranges)
        if ranges and not branches:
            continue
        if hits:
            hit = hits[0]
            hit_action = action_names(hit["action_trigger"].get("action"))
            if len(hit_action) != 1 or hit_action[0] in ("idle", follow) or timer.get("action") == "idle":
                continue
        index, threshold = timer.get("trigger_index"), timer.get("trigger_rate")
        # Parameter gates need runtime state this format cannot express.
        if (timer.get("trigger_name") != "idle" or type(index) is not int or not 0 <= index < 1000 or
                not number(threshold) or not 0 < threshold <= 1 or not follow or timer.get("parameter_range") or
                timer.get("change_focus") is False):
            continue
        idle = "idle" + (str(index) if index else "")
        if idle in stages or idle in ambiguous:
            stages.pop(idle, None)
            ambiguous.add(idle)
            continue
        if branches:
            stages[idle] = dict(Target=drawable, Branches=branches, Threshold=threshold,
                                Follow=follow, StepLabel="限时互动")
            continue
        stages[idle] = dict(Target=drawable, HitAction=hit_action[0], Threshold=threshold,
                            Follow=follow, StepLabel="限时互动", Result="已命中")
        target = mapping(hit.get("action_trigger_active")).get("idle")
        if type(target) is int and target > 0:
            links[idle] = "idle" + str(target)
    # A drawable-free animation trigger samples its parameter at the deadline.
    automatic = {}
    for row in rows:
        trigger = mapping(row.get("action_trigger"))
        index = trigger.get("trigger_index")
        if (not row.get("draw_able_name") and trigger.get("type") == 10 and
                trigger.get("trigger_name") == "idle" and type(index) is int and 0 <= index < 1000):
            automatic.setdefault("idle" + (str(index) if index else ""), []).append(row)
    for idle, group in automatic.items():
        threshold = group[0]["action_trigger"].get("trigger_rate")
        if (idle in stages or idle in ambiguous or not number(threshold) or not 0 < threshold <= 1 or
                any(row["action_trigger"].get("trigger_rate") != threshold for row in group)):
            continue
        branches = action_ranges(group, automatic=True)
        if branches:
            stages[idle] = dict(Branches=branches, Threshold=threshold, Automatic=True)

    # A plain deadline may switch directly to an idle, or have no tap
    # counterpart. Never make the entry button the only way out of its own page.
    deadlines = {}
    for row in rows:
        trigger = mapping(row.get("action_trigger"))
        index = trigger.get("trigger_index")
        if (trigger.get("type") == 10 and trigger.get("trigger_name") == "idle" and
                type(index) is int and 0 <= index < 1000):
            deadlines.setdefault("idle" + (str(index) if index else ""), []).append(row)
    for idle, group in deadlines.items():
        if idle in stages or idle in ambiguous or len(group) != 1:
            continue
        row = group[0]
        trigger = row["action_trigger"]
        threshold = trigger.get("trigger_rate")
        follow = timed_action(row)
        if (not follow or follow == idle or not number(threshold) or not 0 < threshold <= 1 or
                trigger.get("parameter_range") or trigger.get("change_focus") is False):
            continue
        drawable = row.get("draw_able_name")
        controls = [x for x in by_drawable.get(drawable, []) if x is not row]
        if any(mapping(x.get("action_trigger")).get("type") != 2 for x in controls) or len(controls) > 1:
            continue
        hit = timed_action(controls[0]) if controls else None
        if hit and hit not in (idle, follow):
            stages[idle] = dict(Target=drawable, HitAction=hit, Threshold=threshold,
                                Follow=follow, StepLabel="限时互动", Result="已命中")
            continue
        stage = dict(Automatic=True, Threshold=threshold, Follow=follow)
        destination = mapping(row.get("action_trigger_active")).get("idle")
        if trigger.get("action") != "idle" and type(destination) is int and 0 <= destination < 1000:
            stage["NextIdle"] = "idle" + (str(destination) if destination else "")
        stages[idle] = stage

    # Number only unambiguous chains. A cycle is not a completed combo.
    for start in stages.keys() - set(links.values()):
        chain = []
        node = start
        while node in stages and node not in chain:
            chain.append(node)
            node = links.get(node)
        if node in stages or len(chain) < 2 or any(list(links.values()).count(k)>1 for k in chain):
            continue
        for i, name in enumerate(chain, 1):
            stages[name].update(StepLabel="连击 %d/%d" % (i,len(chain)),
                                Result="连击成功" if i==len(chain) else "已命中，准备下一段")
    return stages


def idle_name(index):
    return "idle" + str(index or "")


def collect(templates, controls):
    grouped = {}
    for row in controls.values():
        grouped.setdefault(row["ship_skin_id"], []).append(row["id"])
    collected = {}
    for skin in templates.values():
        if not isinstance(skin, dict):
            continue
        key = skin.get("painting", "").lower()
        if not re.fullmatch(r"[a-z0-9_-]{1,120}", key):
            continue
        ids = skin.get("ship_l2d_id") or []
        keys = list(ids) if isinstance(ids, list) else []
        keys.extend(grouped.get(skin["id"], []))
        rows = {str(i): controls[str(i)] for i in keys if str(i) in controls}
        if skin.get("l2d_animations") or rows:
            if key in collected:
                old, prior = collected[key]
                if prior:
                    skin = old
                rows = {**prior, **rows}
            collected[key] = skin, rows
    return collected


def normalize(row, order):
    trigger = mapping(row.get("action_trigger"))
    active = mapping(row.get("action_trigger_active"))
    parts = mapping(row.get("parts_data"))
    out = dict(RuleId=row["id"], SourceOrder=order, Id=row.get("draw_able_name") or "",
               Type=trigger.get("type", 0), Raw=row)
    for obj, keys in [(row, "offset_x offset_y revert smooth revert_smooth start_value drag_direct mode"),
                      (active, "enable ignore"), (trigger, "target click_cd")]:
        for key in keys.split():
            if key in obj:
                out["".join(word.title() for word in key.split("_"))] = obj[key]
    for obj, key, dest in [(row, "range_abs", "RangeAbs"), (row, "revert_action_index", "RevertActionIndex"),
                           (active, "repeat_flag", "RepeatFlag"), (trigger, "down", "Down"),
                           (trigger, "reset", "HoldReset")]:
        if key in obj:
            out[dest] = bool(obj[key])
    if parts:
        out.update(Parts=parts["parts"], PartsType=parts.get("type", 1))
    if row.get("parameter", "").lower().startswith("empty"):
        out["Placeholder"] = True
    if row.get("range"):
        out["Bounds"] = row["range"]
    reset = row.get("revert_idle_index")
    if reset:
        out["RevertIdle"] = ["1"] if str(reset) == "1" else [idle_name(i) for i in reset]
    if out["Type"] != 2 and "num" in trigger:
        num = trigger["num"]
        out["HoldNum"] = num if isinstance(num, list) else [num]
    if out["Type"] != 2 and "time" in trigger:
        out["HoldTime"] = trigger["time"]
    if trigger.get("parameter"):
        out["Input"] = trigger["parameter"]
    for key, dest in [("idle_enable", "IdleEnable"), ("idle_ignore", "IdleIgnore")]:
        if key in active:
            out[dest] = [dict(Idle=idle_name(i), Actions=a) for i, a in active[key]]
    if "action_list" in active:
        out["ActiveList"] = [dict(Action=x["action"], Time=x["time"]) for x in active["action_list"]]
    if "const_fit" in trigger:
        out["ConstFit"] = [dict(Idle=idle_name(x["idle"]), Target=x["target"]) for x in trigger["const_fit"]]
        out["RemoveCom"] = trigger.get("remove_com_list", [])
    links = mapping(row.get("relation_parameter")).get("list", [])
    if links:
        out["Relation104"] = [dict(Parameter=x["name"], Idle=idle_name(x["idle"]), Mode=x.get("mode"),
                                   Target=x["target"], Time=x["time"]) for x in links if x["type"] == 104]
    return out


def create(templates, controls, tips=None):
    result = {}
    order = {k: i for i, k in enumerate(controls)}
    for key, (skin, records) in collect(templates, controls).items():
        rows = list(records.values())
        rules = []
        for rid, row in records.items():
            rule = normalize(row, order[rid])
            listener = listener_rule(row)
            trigger = mapping(row.get("action_trigger"))
            active = mapping(row.get("action_trigger_active"))
            actions = trigger.get("action") or []
            if isinstance(actions, str):
                actions = [actions]
            actions = [x for x in actions if isinstance(x, str) and x] if isinstance(actions,list) else []
            idle = active.get("idle")
            indices = idle if isinstance(idle, list) else [idle]
            targets = ["idle" + (str(i) if i else "") for i in indices if type(i) is int and 0 <= i < 1000]
            rule.update(Actions=actions, Next=targets, Focus=bool(active.get("idle_focus")))
            rule["Type"] = trigger.get("type") if type(trigger.get("type")) is int else 0
            if (rule["Type"] == 13 and isinstance(trigger.get("parameter"), str) and
                    number(trigger.get("rate")) and trigger["rate"] > 0):
                rule["MoveInput"] = trigger["parameter"]
                rule["MoveRate"] = trigger["rate"]
                if number(trigger.get("num")):
                    rule["MoveThreshold"] = trigger["num"]
            if (rule["Type"] == 10 and isinstance(trigger.get("trigger_name"), str) and
                    trigger["trigger_name"] not in ("", "idle") and number(trigger.get("target")) and
                    type(trigger.get("trigger_index")) is int and 0 <= trigger["trigger_index"] < 1000 and
                    number(trigger.get("trigger_rate")) and 0 < trigger["trigger_rate"] <= 1):
                rule["AtClip"] = trigger["trigger_name"]
                rule["AtIdle"] = "idle" + str(trigger["trigger_index"] or "")
                rule["AtFraction"] = trigger["trigger_rate"]
                rule["AtValue"] = trigger["target"]
                if number(row.get("revert")) and row["revert"] > 0:
                    rule["RevertSeconds"] = row["revert"] / 1000
            if rule["Type"] == 15 and type(trigger.get("index")) is int:
                rule["Cell"] = trigger["index"]
            if rule["Type"] == 16 and trigger.get("win") in (0, 1):
                rule["Win"] = bool(trigger["win"])
            if rule["Type"] == 9 and number(trigger.get("num")) and isinstance(trigger.get("parameter"), str):
                rule["GateParameter"] = trigger["parameter"]
                rule["GateValue"] = trigger["num"]
            if rule["Type"] == 8 and number(trigger.get("delta")) and trigger["delta"] > 0:
                rule["ChargeSeconds"] = trigger["delta"]
                rule["SnapMode"] = mapping(row.get("parts_data")).get("type", 1)
                reset = row.get("revert_idle_index")
                if isinstance(reset, list):
                    rule["ResetActions"] = ["idle" + (str(i) if i else "") for i in reset if type(i) is int and i >= 0]
            if rule["Type"] == 3:
                steps = trigger.get("action_list")
                if isinstance(steps, list) and steps and all(isinstance(step, dict) for step in steps):
                    release = None
                    if trigger.get("last"):
                        release = steps[-1].get("action")
                        steps = steps[:-1] if isinstance(release, str) and release else []
                    elif trigger.get("focus"):
                        steps = []
                    names = [step.get("action") for step in steps]
                    times = [trigger.get("time", step.get("time")) for step in steps]
                    if (steps and all(isinstance(name, str) and name and name != "idle" for name in names)
                            and all(number(t) and 0 < t <= 60 for t in times)):
                        rule["HoldActions"], rule["HoldSeconds"] = names, times
                        if release:
                            rule["ReleaseAction"] = release
            cooldown = row.get("limit_time")
            rule["LimitTime"] = cooldown if number(cooldown) and cooldown >= 0 else 0
            if listener:
                rule["Listener"] = listener
                if row.get("revert_idle_index") == "1":
                    listener["ResetOnIdleChange"] = True
            if trigger.get("type") == 6:
                steps = trigger.get("action_list")
                # Never filter or deduplicate steps: their positions also index
                # relation_value, and an empty action is a parameter-only step.
                if (isinstance(steps, list) and steps and
                        all(isinstance(step, dict) and isinstance(step.get("action", ""), str) for step in steps)):
                    rule["Sequence"] = [step.get("action", "") for step in steps]
                    resets = trigger.get("reset_index_action") or []
                    if isinstance(resets, str):
                        resets = [resets]
                    rule["ResetActions"] = [x for x in resets if isinstance(x, str) and x] if isinstance(resets, list) else []
                    relations = []
                    links = mapping(row.get("relation_parameter")).get("list", [])
                    for link in links if isinstance(links, list) else []:
                        if not isinstance(link, dict) or link.get("type") != 103:
                            continue
                        name, values = link.get("name"), link.get("relation_value")
                        if (not isinstance(name, str) or not name or not isinstance(values, list) or
                                len(values) != len(steps) or not all(map(number, values))):
                            continue
                        smooth = link.get("smooth", row.get("smooth", 0))
                        relation = dict(Parameter=name, Values=values,
                                        Mode=link.get("mode") if type(link.get("mode")) is int else 0,
                                        Smooth=smooth if number(smooth) and smooth >= 0 else 0)
                        bounds = link.get("range")
                        if (isinstance(bounds, list) and len(bounds) >= 2 and
                                all(map(number, bounds)) and bounds[0] < bounds[-1]):
                            relation["Range"] = bounds
                        relations.append(relation)
                    rule["Relations"] = relations
            param = row.get("parameter")
            axes = {link.get("type"):link.get("name") for link in mapping(row.get("relation_parameter")).get("list",[]) if isinstance(link,dict)}
            if axes.get(101) or axes.get(102):
                param = axes.get(102) or axes[101]
                if axes.get(101) and axes.get(102):
                    rule["Horizontal"] = axes[101]
                elif axes.get(101):
                    rule["SingleX"] = True
            if isinstance(param, str) and param and not param.lower().startswith("empty"):
                rule["Parameter"] = param
                target = trigger.get("target")
                bounds = mapping(row.get("parts_data")).get("parts") or row.get("range")
                if isinstance(bounds, list) and 2 <= len(bounds) <= 32 and all(map(number,bounds)) and bounds[0]<bounds[-1]:
                    rule["Range"] = sorted(set(bounds))
                    x,y = row.get("offset_x",0),row.get("offset_y",0)
                    rule["Axis"] = 1 if "Horizontal" in rule else (2 if abs(x)>abs(y) else 1) if x or y else {1:1,2:2}.get(row.get("drag_direct"),0)
                    rule["Keep"] = row.get("revert")==-1
                if number(target) and trigger.get("circle"):
                    rule["Toggle"] = target
            if rule.get("SingleX"):
                rule["Axis"] = 2
            kind = rule["Type"]
            if kind == 0 and mapping(row.get("offset_circle")):
                rule["Circle"] = True
            if kind == 2:
                bounds = rule.get("Bounds") or rule.get("Range") or []
                offsets = [abs(rule.get(k, 0)) for k in ("OffsetX", "OffsetY")]
                valid = [v if 0 < v < 5000 and (v <= 100 or rule.get("Horizontal")) else 0 for v in offsets]
                if rule.get("Parameter") and len(bounds) >= 2 and bounds[-1]-bounds[0] > 2 and any(valid):
                    rule["Axis"] = 2 if valid[0] > valid[1] else 1
                else:
                    rule.pop("Axis", None)
            elif kind not in (0, 1, 4):
                rule.pop("Axis", None)
            rules.append(rule)
        delays = {k:round(v*1000) for k,v in mapping(skin.get("l2d_voice_calibrate")).items() if number(v) and abs(v)<=10}
        item = dict(Rules=rules,SkinId=int(skin["id"]),Package=int(skin["ship_group"]),
                    Index=int(skin["group_index"]),Delays=delays,Title=skin.get("name") or "",Timed=timed_rules(rows))
        limits = action_limits(rows)
        if limits:
            item["Limits"] = limits
        other = mapping(templates.get(str(mapping(skin.get("change_skin")).get("next"))))
        if other and mapping(other.get("change_skin")).get("next")==skin["id"] and other.get("ship_group")==skin["ship_group"] and not other.get("ship_l2d_id"):
            item["Alternate"] = other.get("painting")
        if tips and str(skin["id"]) in tips:
            item["Tips"] = tips[str(skin["id"])]
        result[key] = item
    return result

def canonical(data):
    return json.dumps(data, ensure_ascii=False, sort_keys=True, allow_nan=False, separators=(",", ":")).encode()


def save(path, data):
    content = canonical(data)
    if path.exists() and path.read_bytes() == content:
        return
    path.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.NamedTemporaryFile(dir=path.parent, delete=False) as f:
        temp = Path(f.name)
        f.write(content)
    try:
        os.replace(temp, path)
    finally:
        temp.unlink(missing_ok=True)


def envelope(entries, source, hashes):
    data = dict(SchemaVersion=2, Source=source, Revision=hashes, SkinCount=len(entries),
                RuleCount=sum(len(v["Rules"]) for v in entries.values()), Entries=entries)
    data["Sha256"] = hashlib.sha256(canonical(data)).hexdigest()
    return data


def fallback(states, actions):
    entries = {}
    for key in sorted(states.keys() | actions.keys()):
        state = states.get(key, {})
        choices = actions.get(key, {})
        zones = set(choices)
        for field in ("Actions", "Switches", "Focus", "Drags", "Alternatives"):
            zones.update(state.get(field, {}))
        rules = []
        for index, zone in enumerate(sorted(zones)):
            names = state.get("Alternatives", {}).get(zone) or choices.get(zone, [])
            primary = state.get("Actions", {}).get(zone)
            if primary and primary not in names:
                names = [primary] + names
            switch = state.get("Switches", {}).get(zone, {})
            axis = switch.get("DragAxis", 0)
            rule = dict(Id=zone, RuleId=index + 1, SourceOrder=index, Type=0 if axis and not names else 2,
                        Actions=names, Next=[state["After"][n] for n in names if n in state.get("After", {})])
            if zone in state.get("Focus", {}):
                rule.update(Focus=True, Next=[state["Focus"][zone]])
            if switch:
                rule.update(Parameter=switch["Parameter"], Axis=axis, Keep=switch.get("KeepPosition", False))
                if axis:
                    rule.update(Range=switch.get("Steps"), Parts=switch.get("Steps"))
                else:
                    rule["Toggle"] = switch.get("Target")
            rules.append(rule)
        entries[key] = dict(Rules=rules, Preset=state, Triggers=choices, Timed=state.get("Timed", {}))
    return entries


def read(path):
    return json.loads(read_bytes(path.open("rb")).decode("utf-8-sig"))


def optional_catalog(path):
    # A corrupt peer must never prevent rebuilding a valid catalog.
    if path.is_file():
        try:
            data = read(path)
            rows = data.get("Entries", data)
            if all(isinstance(v, dict) and isinstance(v.get("Rules"), list) for v in rows.values()):
                return rows
        except (AttributeError, OSError, TypeError, ValueError):
            pass
    return {}


def audit(dest, official, backup, controls=None):
    path = dest.parent / "catalog-audit.json"
    try:
        report = read(path) if path.exists() and controls is None else {}
    except (OSError, ValueError):
        report = {}
    if controls is not None:
        rules = [r for v in official.values() for r in v["Rules"]]
        seen = Counter(str(r["RuleId"]) for r in rules)
        report = dict(RawRows=len(controls), Linked=len(seen), Mounted=len(rules),
                      Shared={k: n for k, n in seen.items() if n > 1},
                      Unmapped=[r for k, r in controls.items() if k not in seen],
                      Types=dict(Counter(r["Type"] for r in rules)),
                      Negative=sum(r.get("offset_x", 0) < 0 or r.get("offset_y", 0) < 0 for r in controls.values()),
                      SharedParameters={k: {p: n for p, n in Counter(r.get("Parameter") for r in v["Rules"]).items()
                                            if p and n > 1} for k, v in official.items()},
                      Tips=sum("Tips" in v for v in official.values()))
        if len(seen) + len(report["Unmapped"]) != len(controls):
            raise ValueError("rule reconciliation failed")
    if backup:
        report["FallbackSkins"] = len(backup)
        report["FallbackRules"] = sum(len(v["Rules"]) for v in backup.values())
    if official and backup:
        def features(item):
            for rule in item.get("Rules", []):
                zone = rule["Id"]
                for action in rule.get("Actions", []):
                    yield zone + ":action:" + action
                for name in rule.get("Next", []):
                    yield zone + ":idle:" + name
                if rule.get("Parameter"):
                    yield zone + ":parameter:" + rule["Parameter"]
                if rule.get("Type") not in (0, 2):
                    yield zone + ":type:" + str(rule["Type"])
                for field in ("Listener", "Relation104", "Parts", "Enable", "Ignore", "Toggle", "Down"):
                    if rule.get(field):
                        yield zone + ":" + field + ":" + canonical(rule[field]).decode()
        diff = {}
        for key in sorted(official.keys() | backup.keys()):
            a, b = set(features(official.get(key, {}))), set(features(backup.get(key, {})))
            category = "none" if key not in backup else "partial" if a - b else "full"
            diff[key] = dict(Category=category, OfficialOnly=sorted(a-b), FallbackOnly=sorted(b-a))
        report.update(Differences=diff, Coverage=dict(Counter(x["Category"] for x in diff.values())),
                      Empty={k: diff[k]["Category"] for k, v in official.items() if not v["Rules"]})
    save(path, report)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("dest", nargs="?", type=Path)
    parser.add_argument("local", nargs="?", type=Path)
    parser.add_argument("--baseline", type=Path)
    parser.add_argument("--source")
    parser.add_argument("--compare", type=Path)
    parser.add_argument("--fallback", nargs=3, type=Path)
    args = parser.parse_args()
    if args.fallback:
        a, b, dest = args.fallback
        entries = fallback(read(a), read(b))
        data = envelope(entries, "local-interaction", {p.name: hashlib.sha256(p.read_bytes()).hexdigest() for p in (a, b)})
        other = dest.with_name("live-catalog.json")
        audit(dest, optional_catalog(args.compare or other), entries)
    else:
        dest = args.dest
        if not dest:
            parser.error("destination required")
        hashes, tips = {}, {}
        (templates, controls), source = load_tables(args.local, hashes)
        if args.local:
            for root in (args.local, args.local / "CN", args.local.parent):
                path = root / "sharecfg/ship_l2d_tips.lua"
                if path.is_file():
                    raw = read_bytes(path.open("rb"))
                    hashes[path.stem] = hashlib.sha256(raw).hexdigest()
                    tips = parse_lua_records(raw.decode("utf-8-sig"), path.stem)
                    break
        entries = create(templates, controls, tips)
        data = envelope(entries, args.source or source, hashes)
        if len(entries) < 150 or data["RuleCount"] < 1000:
            raise ValueError("配置数据不完整，保留旧版")
        baseline = args.baseline or dest
        if "AzurLaneData@" in source and baseline.exists():
            raise ValueError("Lua unavailable, retaining existing catalog")
        other = dest.with_name("live-catalog-fallback.json")
        audit(dest, entries, optional_catalog(args.compare or other), controls)
        if baseline.exists():
            prior = optional_catalog(baseline)
            report_path = dest.parent / "catalog-audit.json"
            report = read(report_path)
            report["BaselineEmpty"] = {k: ("recovered" if entries.get(k, {}).get("Rules") else "empty")
                                       for k, v in prior.items() if not v.get("Rules")}
            report["NoLongerLinked"] = [k for k, v in prior.items() if v.get("Rules") and not entries.get(k, {}).get("Rules")]
            save(report_path, report)
    save(dest, data)
    print(data["Source"], data["SkinCount"], data["RuleCount"], data["Sha256"])


if __name__ == "__main__":
    main()
