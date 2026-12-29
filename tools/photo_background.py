"""Draws the background and the rough edge of the photos in the panel. Own drawing, no game picture is used. Needs numpy and pillow."""
import sys
import numpy as np
from PIL import Image, ImageFilter

SIDE, BIG = 256, 1024
rng = np.random.default_rng(158)


def noise(cells_x, cells_y):
    small = Image.fromarray((rng.random((cells_y, cells_x)) * 255).astype('uint8'))
    return np.asarray(small.resize((BIG, BIG), Image.BICUBIC)).astype(float) / 255 - .5


def strokes(count, length, width, seed_angle):
    """Many short brush strokes, each a little lighter or darker."""
    field = np.zeros((BIG, BIG))
    ys, xs = np.mgrid[0:BIG, 0:BIG]
    for _ in range(count):
        x, y = rng.random(2) * BIG
        angle = seed_angle + rng.normal(0, .45)
        l, w = length * rng.uniform(.6, 1.4), width * rng.uniform(.5, 1.5)
        r = int(l + w) + 2
        x0, x1, y0, y1 = max(0, int(x - r)), min(BIG, int(x + r)), max(0, int(y - r)), min(BIG, int(y + r))
        px, py = xs[y0:y1, x0:x1] - x, ys[y0:y1, x0:x1] - y
        along, across = px * np.cos(angle) + py * np.sin(angle), -px * np.sin(angle) + py * np.cos(angle)
        inside = np.clip(1.5 - np.maximum(np.abs(along) / l, 0) * 1.5, 0, 1) * np.clip((1 - np.abs(across) / w) * 3, 0, 1)
        hair = .75 + .25 * np.sin(across * 1.3 + rng.random() * 6)
        amount = inside * hair * .7
        field[y0:y1, x0:x1] = field[y0:y1, x0:x1] * (1 - amount) + rng.normal(0, 1) * amount
    return field


ys, xs = (np.mgrid[0:BIG, 0:BIG] + .5) / BIG
# Lighter behind the head, darker below and at the edges.
light = np.exp(-(((xs - .52) / .42) ** 2 + ((ys - .34) / .38) ** 2))
paint = .55 * strokes(700, 90, 16, -.7) + .35 * strokes(1200, 40, 7, .5)
paint = paint / paint.std()
value = .16 + .20 * light + .020 * paint + .02 * noise(5, 5)
warm = np.clip(light + .15 * noise(4, 4), 0, 1)[..., None]
color = (1 - warm) * np.array([.50, .92, .86]) + warm * np.array([.66, .98, .84])
back = np.clip(value[..., None] * color, 0, 1)
Image.fromarray((back * 255).astype('uint8')).resize((SIDE, SIDE), Image.LANCZOS).save(sys.argv[1] + '/PhotoBack.png', optimize=True)

# The edge: black, torn by a dry brush, with single hairs that reach inwards.
edge = np.minimum.reduce([xs, 1 - xs, ys, 1 - ys])
sides = np.argmin(np.stack([xs, 1 - xs, ys, 1 - ys]), axis=0)
rough = np.where(sides < 2, noise(6, 90) + .8 * noise(4, 220), noise(90, 6) + .8 * noise(220, 4))
wave = noise(9, 9)
reach = .036 + .034 * rough + .022 * wave
black = np.clip((reach - edge) * 160, 0, 1)
black = np.maximum(black, np.clip((.012 - edge) * 300, 0, 1))
front = np.zeros((BIG, BIG, 4), 'uint8')
front[..., :3] = (5, 6, 6)
front[..., 3] = (black * 255).astype('uint8')
Image.fromarray(front).resize((SIDE, SIDE), Image.LANCZOS).save(sys.argv[1] + '/PhotoEdge.png', optimize=True)
