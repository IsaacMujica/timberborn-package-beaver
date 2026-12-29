"""Five bodies of our own that are far from a beaver's shape, to try the copying of animations on. The sixth is boxes_like_blockbench.mjs.
Usage: python sample_bodies.py <out folder>     (needs `pip install bpy`). Everything is made from the practice body by moving its bones."""
import copy
import os
import sys

import practice_body as body

START = copy.deepcopy(body.BONES)
FLAT = dict(body.FLAT)


def add(*parts):
    """Vectors as plain numbers."""
    return tuple(sum(p) for p in zip(*parts))


def reshape(leg=1., arm=1., tall=1., wide=1., head=1., tail=1.):
    """Every bone gets its own length and thickness, and its children stay on its end."""
    bones, moved = {}, {}
    for name, (parent, a, b, r, s) in START.items():
        first = name.split('.')[0]
        long = {'thigh': leg, 'shin': leg, 'arm': arm, 'forearm': arm, 'hips': tall, 'chest': tall, 'head': head, 'tail': tail}.get(first, 1)
        thick = {'hips': wide, 'chest': wide, 'head': head, 'thigh': (1 + wide) / 2, 'arm': (1 + wide) / 2}.get(first, 1)
        off = moved.get(parent, (0, 0, 0))
        start = add(a, off)
        if first == 'thigh': start = (start[0] * wide, *start[1:])
        if first == 'arm': start = (start[0] * wide, start[1], start[2])
        end = add(start, tuple((q - p) * long for p, q in zip(a, b)))
        bones[name] = (parent, start, end, r * thick, s * thick)
        moved[name] = tuple(q - p for p, q in zip(b, end))
    down = min(min(a[2] - r, b[2] - s) for n, (_, a, b, r, s) in bones.items() if n.startswith('foot')) - min(START['foot.L'][1][2] - .028, START['foot.L'][2][2] - .024)
    return {n: (p, add(a, (0, 0, -down)), add(b, (0, 0, -down)), r, s) for n, (p, a, b, r, s) in bones.items()}


def mole(): return reshape(leg=.75, arm=.85, tall=.85, wide=1.3, tail=.5), {}


def otter(): return reshape(leg=1., arm=1.1, tall=1.35, wide=.8, tail=1.7), {'tail.end': (1, 1, 1)}


def raccoon(): return reshape(arm=1.5, head=1.35, tail=1.2), {'tail.end': (1.3, 1, 1.3)}


def hare():
    bones = reshape(leg=1.7, wide=.85, tail=.35)
    x, y, z = bones['head'][1]
    bones['ear.L'] = ('head', (x + .035, y - .03, z + .06), (x + .06, y + .03, z + .24), .024, .014)
    return bones, {}


def dragon():
    bones = reshape(leg=1.1, tail=1.3)
    x, y, z = bones['chest'][2]
    bones['wing.L'] = ('chest', (.05, y + .09, z - .06), (.22, y + .16, z + .10), .034, .030)
    bones['wingtip.L'] = ('wing.L', (.22, y + .16, z + .10), (.46, y + .20, z + .02), .030, .020)
    a = bones['tail'][1]
    bones['tail2'] = ('hips', add(a, (.06, 0, .07)), add(a, (.12, .13, .10)), .036, .024)
    bones['tail2.end'] = ('tail2', add(a, (.12, .13, .10)), add(a, (.17, .28, .09)), .024, .016)
    return bones, {'wing.L': (1, .4, 1.6), 'wingtip.L': (1, .4, 1.6)}


if __name__ == '__main__':
    for make in (mole, otter, raccoon, hare, dragon):
        body.BONES, flat = make()
        body.FLAT = {**FLAT, **flat}
        body.EARS = make is not hare
        body.main(os.path.abspath(sys.argv[1]), make.__name__.capitalize())
