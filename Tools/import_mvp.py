"""Flatten the authoritative heterogeneous fact arrays for Unity JsonUtility. No gameplay values change."""
import json
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
source = ROOT / "Design/Beneath_the_Veil_MVP_Floors_v1.2.json"
data = json.loads(source.read_text(encoding="utf-8-sig"))
for floor in data["floors"]:
    for claim in floor["claims"]:
        claim["fact"] = ":".join(map(str, claim["fact"]))
target = ROOT / "Assets/Game/Data/MvpConfiguration.json"
target.write_text(json.dumps(data, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
print(f"Imported {len(data['floors'])} floors and {sum(len(f['claims']) for f in data['floors'])} claims into {target}")
