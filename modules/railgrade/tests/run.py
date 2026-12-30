"""Run with the same offline Lua runtime as the other UE4SS module tests."""
from pathlib import Path
import os
import sys

root = Path(__file__).resolve().parents[3]
sys.path.insert(0, str(root / 'artifacts/astroneer/python'))
from lupa.lua54 import LuaRuntime

os.chdir(root)
for path in sorted(Path('modules/railgrade/Scripts').glob('*.lua')):
    LuaRuntime().compile(path.read_text(encoding='utf-8'))
for case in ('protocol', 'bindings', 'bridge'):
    path = Path(__file__).with_name(case + '_test.lua')
    LuaRuntime().execute(path.read_text(encoding='utf-8'))
    print(f'RAILGRADE {case} checks passed.')
