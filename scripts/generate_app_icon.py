"""Rebuild the application's original geometric icon (requires Pillow)."""
from pathlib import Path
from PIL import Image, ImageDraw

assets = Path(__file__).resolve().parents[1] / 'src/CourseOrganizer.App/Assets'
assets.mkdir(parents=True, exist_ok=True)
scale = 4
im = Image.new('RGBA', (256 * scale, 256 * scale))
d = ImageDraw.Draw(im)
def box(bounds, radius, fill):
    d.rounded_rectangle(tuple(int(x * scale) for x in bounds), radius=int(radius * scale), fill=fill)

box((8, 8, 248, 248), 54, '#1769CA')
box((38, 64, 123, 172), 15, '#B5E8FF')
box((40, 78, 219, 206), 17, '#F3FAFF')
box((63, 48, 109, 159), 8, '#FFFFFF')
box((118, 42, 160, 159), 8, '#67DBCC')
box((169, 54, 203, 159), 8, '#BDDFFF')
box((39, 110, 219, 207), 16, '#FFFFFF')
box((63, 137, 149, 145), 4, '#1769CA')
box((63, 158, 121, 166), 4, '#76ABD9')
box((178, 130, 198, 184), 5, '#25A99B')
im = im.resize((256, 256), Image.Resampling.LANCZOS)
im.save(assets / 'AppIcon.png')
im.save(assets / 'AppIcon.ico', sizes=[(16,16),(20,20),(24,24),(32,32),(48,48),(64,64),(128,128),(256,256)])
