"""Verify duplicate registry data, GUID links, and matching experiment IDs. Run from checkout root."""
from pathlib import Path
import re

assets = Path("Assets")
paths = [assets / "Resources/MissionRegistry.asset", assets / "ScriptableObjects/MissionRegistry.asset"]
contents = [p.read_text(encoding="utf-8-sig") for p in paths]
assert contents[0] == contents[1], "registry copies have drifted"
guids = re.findall(r"fileID: 11400000, guid: ([0-9a-f]{32})", contents[0])
assert len(guids) == len(set(guids)) == 17
new = assets / "ImpossibleScience"
expected = {f"s{field}-{unit}" for field in (1, 2) for unit in range(1, 8)}
models = set()
for f in (new / "Runtime").glob("*Missions.cs"):
    models.update(re.findall(r'new Mission\(\s*"(s[12]-[1-7])"', f.read_text()))
assert models == expected, (models, expected)
rows = {}
for f in (new / "Missions").glob("*.asset"):
    data = f.read_text()
    mid = re.search(r"^  missionId: impossible_(s[12]-[1-7])$", data, re.M).group(1)
    guid = re.search(r"^guid: (\w+)$", f.with_suffix(".asset.meta").read_text(), re.M).group(1)
    order = int(re.search(r"^  displayOrder: (\d+)$", data, re.M).group(1))
    assert "  isImplemented: 1" in data
    assert re.findall(r"^  - stepId: (\w+)$", data, re.M) == ["impossible_prepare", "impossible_record"]
    assert re.findall(r"^    associatedState: (\d+)$", data, re.M) == ["2", "3"]
    assert mid not in rows
    rows[mid] = (guid, order)
assert set(rows) == expected
assert sorted(order for guid, order in rows.values()) == list(range(4, 18))
assert guids[3:] == [rows[mid][0] for mid in sorted(expected)]
all_guids = {}
for f in assets.rglob("*.meta"):
    m = re.search(r"^guid: ([0-9a-f]{32})$", f.read_text(encoding="utf-8-sig"), re.M)
    if m:
        all_guids.setdefault(m.group(1), []).append(f)
for f in new.rglob("*.meta"):
    m = re.search(r"^guid: ([0-9a-f]{32})$", f.read_text(), re.M)
    assert m and all_guids[m.group(1)] == [f]
    assert f.with_suffix("").exists()
for guid in guids:
    assert len(all_guids[guid]) == 1 and all_guids[guid][0].with_suffix("").is_file()
scene = (assets / "Scenes/PlanetSurvivalMain.unity").read_text()
assert "PlanetSurvival.Core.UI.MissionConsoleUI" in scene
assert "PlanetSurvival.Core.Mission.MissionManager" in scene
print("Main scene hooks present; identical registries, 17 resolvable GUIDs, 14 unique topic IDs and both state steps.")
