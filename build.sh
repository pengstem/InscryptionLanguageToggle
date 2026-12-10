#!/usr/bin/env bash
set -euo pipefail
cd -- "$(dirname -- "${BASH_SOURCE[0]}")"

if [[ $# -gt 2 || ${1:-} == --help ]]; then
  echo 'Usage: ./build.sh [game directory] [BepInEx core directory]'
  echo 'GameManagedDir may be set separately (for example, for a macOS .app).'
  exit 0
fi

game_dir=${1:-${GameDir:-$HOME/.local/share/Steam/steamapps/common/Inscryption}}
managed_dir=${GameManagedDir:-$game_dir/Inscryption_Data/Managed}
core_dir=${2:-${BepInExCoreDir:-$game_dir/BepInEx/core}}

dotnet build InscryptionLanguageToggle.csproj -c Release -o bin/release \
  "-p:GameManagedDir=$managed_dir" "-p:BepInExCoreDir=$core_dir"

mkdir -p dist
cp bin/release/InscryptionLanguageToggle.dll dist/
python3 - <<'PY'
import json
from pathlib import Path
from zipfile import ZIP_DEFLATED, ZipFile

metadata = json.loads(Path("manifest.json").read_text(encoding="utf-8"))
path = Path("dist") / f"{metadata['name']}-{metadata['version_number']}.zip"
staging = path.with_suffix(".tmp")
with ZipFile(staging, "w", ZIP_DEFLATED) as archive:
    for file in ("manifest.json", "README.md", "icon.png", "docs/TECHNICAL.md", "LICENSE"):
        archive.write(file)
    archive.write("dist/InscryptionLanguageToggle.dll", "plugins/InscryptionLanguageToggle.dll")
staging.replace(path)
print(path)
PY
