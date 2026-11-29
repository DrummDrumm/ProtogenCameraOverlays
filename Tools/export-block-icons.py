"""Copies the SDX2 weapon block icons to previews/block-icons as PNG, for the preview pictures only.
The plugin itself draws the game's own textures. Needs Pillow. The copies are the mod authors' work: keep them local."""
import glob, os, sys
from PIL import Image

src = sys.argv[1] if len(sys.argv) > 1 else r"C:\Program Files (x86)\Steam\steamapps\workshop\content\244850\3580645761\Textures\GUI\Icons\Cubes"
out = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "previews", "block-icons")
os.makedirs(out, exist_ok=True)
n = 0
for f in glob.glob(os.path.join(src, "sdx_*.dds")):
    Image.open(f).convert("RGBA").save(os.path.join(out, os.path.splitext(os.path.basename(f))[0] + ".png"))
    n += 1
print(n, "icons to", os.path.normpath(out))
