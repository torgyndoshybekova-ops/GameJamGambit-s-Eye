"""Pack A enemies: Boggle, Quickling, Magmin and the Mimic chest, in one Blender session.

Each enemy has its own script, SM_Enemy_<Name>.py (shared helpers in enemy_kit.py); this runner
just builds the four of them:

  blender -b --factory-startup -P Art/Scripts/SM_Enemy_PackA.py [-- --no-render --no-save]
"""
import os
import runpy
import sys

sys.dont_write_bytecode = True
HERE = os.path.dirname(os.path.abspath(__file__))
PACK = ("Boggle", "Quickling", "Magmin", "MimicChest")

if __name__ == "__main__":
    for name in PACK:
        runpy.run_path(os.path.join(HERE, "SM_Enemy_%s.py" % name), run_name="__main__")
