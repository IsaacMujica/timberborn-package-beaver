"""Draws the pictures of the file sample: freckles, soot stripes and a portrait. All of our own making. Needs Pillow."""
import math, os, random
from PIL import Image, ImageDraw, ImageFilter
OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), 'files', 'BeaverKitSample')

def spread(size, colour, count, shape):
    """Shapes all over a see-through picture, drawn nine times so that they go on over the edges."""
    big = size * 2
    alpha = Image.new('L', (big, big), 0)
    pen, chance = ImageDraw.Draw(alpha), random.Random(158)
    for _ in range(count):
        x, y, one = chance.randrange(big), chance.randrange(big), shape(chance)
        for dx in (-big, 0, big):
            for dy in (-big, 0, big): pen.polygon([(x + dx + px, y + dy + py) for px, py in one], fill=chance.choice((170, 200, 230)))
    # The colour is everywhere and only the alpha changes, so no dark rim shows around a shape.
    picture = Image.new('RGBA', (size, size), colour + (0,))
    picture.putalpha(alpha.resize((size, size), Image.LANCZOS))
    return picture

def dot(chance):
    r = chance.uniform(5, 11)
    return [(r * math.cos(a / 5 * math.pi), r * math.sin(a / 5 * math.pi) * .8) for a in range(10)]

def bar(chance):
    length, thick, turn = chance.uniform(18, 40), chance.uniform(3, 6), chance.uniform(-.35, .35)
    return [(x * math.cos(turn) - y * math.sin(turn), x * math.sin(turn) + y * math.cos(turn)) for x, y in ((-length, 0), (0, -thick), (length, 0), (0, thick))]

def portrait():
    s = 512
    p = Image.new('RGBA', (s, s), (0, 0, 0, 0)); d = ImageDraw.Draw(p)
    fur, dark, light = (176, 98, 44, 255), (96, 52, 28, 255), (226, 170, 112, 255)
    for x in (132, 380): d.ellipse((x - 46, 78, x + 46, 170), fill=dark); d.ellipse((x - 24, 100, x + 24, 150), fill=light)
    d.ellipse((86, 90, 426, 450), fill=fur)
    d.ellipse((150, 262, 362, 432), fill=light)
    for x in (188, 324): d.ellipse((x - 24, 196, x + 24, 250), fill=(30, 20, 16, 255)); d.ellipse((x - 4, 204, x + 12, 220), fill=(255, 255, 255, 255))
    d.ellipse((216, 262, 296, 318), fill=(52, 32, 26, 255))
    d.rounded_rectangle((224, 346, 254, 404), 6, fill=(248, 236, 206, 255)); d.rounded_rectangle((258, 346, 288, 404), 6, fill=(248, 236, 206, 255))
    d.arc((186, 296, 256, 356), 20, 150, fill=dark, width=7); d.arc((256, 296, 326, 356), 30, 160, fill=dark, width=7)
    for x, y in ((130, 290), (150, 316), (120, 322), (382, 290), (362, 316), (392, 322)): d.ellipse((x - 6, y - 5, x + 6, y + 5), fill=dark)
    return p.resize((256, 256), Image.LANCZOS)

spread(512, (255, 238, 206), 520, dot).save(os.path.join(OUT, 'Freckles.png'))
spread(512, (34, 28, 28), 300, bar).save(os.path.join(OUT, 'Soot.png'))
portrait().save(os.path.join(OUT, 'Maple.png'))
