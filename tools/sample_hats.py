"""Draws the two hats of the files sample. Usage: python sample_hats.py <example/files/BeaverKitSample>
The shapes come from hatkit.py."""
import math
import os
import sys

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from hatkit import SKINS, Hat, TAU, v  # noqa: E402

# A head is a twelfth of a tile, so the picture must be laid on it far larger than on a building to look as soft as stock.
SKINS['cloth'] = SKINS['cloth'][:3] + (.035,)
SKINS['metal'] = SKINS['metal'][:3] + (.032,)

SLOPE = math.radians(13)
FIT = np.eye(4)
FIT[:3, 0] = v(.083, 0, 0)
FIT[:3, 1] = v(0, math.sin(SLOPE), math.cos(SLOPE)) * .097
FIT[:3, 2] = v(0, math.cos(SLOPE), -math.sin(SLOPE)) * .083
FIT[:3, 3] = v(0, -.016, -.014)


def leaves():
    "Folktails: a cap of big leaves with a little stalk."
    s = Hat('Folktails')
    s.dome('cloth', '#4e7a34', .60, 1.07, -.05)
    for k in range(9):
        t = k / 9 * TAU
        out = v(math.sin(t), math.cos(t), 0)
        s.leaf(out * .08 + v(0, 0, .62), out + v(0, 0, -.42), out * .5 + v(0, 0, 1), 1.5, .78, 'cloth', ('#5c8a3c', '#7da64c', '#6b983f')[k % 3], None, .16)
    s.tube([(0, 0, .6), (.02, 0, .85), (.12, -.04, 1.02)], .05, 'cloth', '#7d5a36')
    return s


def pot():
    "Iron Teeth: a cooking pot, upside down, with two handles."
    s = Hat('IronTeeth')
    s.turn([(1.16, -.08), (1.12, 0), (1.08, .62), (.98, .74), (0, .76)], 'metal', '#8d949b', 18, lining='#3a3d40')
    s.band('metal', '#b9bfc4', -.10, .02, 1.20, .06)
    for x in (-1, 1):
        s.tube([(1.10 * x, .24, .30), (1.40 * x, .20, .34), (1.40 * x, -.20, .34), (1.10 * x, -.24, .30)], .05, 'metal', '#5c6369')
    s.rivets(1.10, .52, 8, .04, '#b9bfc4', .2)
    return s


for name, hat in (('LeafHat', leaves()), ('PotHat', pot())):
    hat.write(os.path.join(sys.argv[1], name + '.timbermesh'), name, FIT)
    print(name, hat.triangles(), 'triangles')
