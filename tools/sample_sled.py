"""Draws the sled of the code sample, one for each faction. Usage: python sample_sled.py <example/code/mod/BeaverKitSampleCode>
1 is one tile. The beaver stands 1.1 before the middle; its hands are .14 to each side, .21 high and .08 behind it, so the shafts end there."""
import os
import sys

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from hatkit import Hat, SKINS, v  # noqa: E402

# x to the right, y forward, z up here; Unity wants y up and z forward.
FIT = np.eye(4)[[0, 2, 1, 3]]
HANDS = v(.14, 1.02, .21)


# Stock wood shows its picture about 1.3 times on one tile. The strip of it that is used ends after .4, so a longer piece is made of several.
SCALE, LONGEST = 1.3, .3


def cut(points):
    "The same line with more points, so that no piece is too long for the picture."
    points = [v(*p) for p in points]; made = points[:1]
    for a, b in zip(points, points[1:]):
        n = int(np.ceil(np.linalg.norm(b - a) / LONGEST))
        made += [a + (b - a) * k / n for k in range(1, n + 1)]
    return made


def sled(faction):
    s = Hat(faction)
    pale, dark = ('#c9a877', '#8a6238') if faction == 'Folktails' else ('#b3aca0', '#6e5747')
    for x in (-1, 1):
        # The runner bends up in front and goes on as the shaft, as on a sled of branches.
        s.tube([(.21 * x, -.40, .035), (.21 * x, -.19, .035), (.21 * x, .02, .035), (.21 * x, .22, .035), (.21 * x, .38, .09), (.20 * x, .52, .16), HANDS * v(x, 1, 1), HANDS * v(x, 1, 1) + v(0, .05, 0)],
               .027, 'wood', dark, 8, taper=[1, 1, 1, 1, 1, .9, .7, .7])
        for y in (-.28, .16):
            s.tube([(.21 * x, y, .03), (.19 * x, y, .13)], .022, 'wood', dark, 6)
    for y in (-.28, .16):
        s.tube(cut([(-.25, y, .13), (.25, y, .13)]), .022, 'wood', dark, 6)
    for k in range(4):
        x = -.165 + .11 * k
        # Two boards end to end, and the joint is somewhere else in each row.
        joint = (-.10, .0, -.13, -.05)[k]
        for a, b in ((-.37, joint - .004), (joint + .004, .27 - .02 * (k % 2))):
            s.slab([(x - .048, a, .165), (x + .048, a, .165), (x + .048, b, .165), (x - .048, b, .165)], v(0, 0, 1), .025, 'wood', pale)
    for x, z in ((-.09, .235), (.05, .235), (-.02, .335)):
        s.tube(cut([(x, -.32, z), (x + .01, .20, z)]), .058, 'wood', dark, 8)
    s.tube([(-.21, -.06, .18), (-.15, -.06, .30), (-.02, -.06, .405), (.11, -.06, .30), (.21, -.06, .18)], .014, 'wood', pale, 5)
    return s


if __name__ == '__main__':
    SKINS['wood'] = SKINS['wood'][:3] + (SCALE,)
    for faction in ('Folktails', 'IronTeeth'):
        one = sled(faction)
        one.write(os.path.join(sys.argv[1], f'Sled{faction}.timbermesh'), 'Sled' + faction, FIT)
        print(faction, one.triangles(), 'triangles')
