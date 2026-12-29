"""Writes mod/BeaverKit/Blank.Model.timbermesh: one tiny surface with one short clip. Package Beaver puts the shape and the clips of a .glb file into it."""
import pathlib, struct, zlib


def varint(n):
    n &= (1 << 64) - 1; out = bytearray()
    while n > 127: out.append(n & 127 | 128); n >>= 7
    out.append(n); return bytes(out)
def num(f, n): return varint(f << 3) + varint(n)
def data(f, b): return varint(f << 3 | 2) + varint(len(b)) + b
def real(f, x): return varint(f << 3 | 5) + struct.pack('<f', x)
def prop(name, rows): return data(1, name) + num(2, 4) + num(3, len(rows[0])) + data(4, b''.join(struct.pack(f'<{len(row)}f', *row) for row in rows))


still = data(4, real(4, 1)) + data(5, real(1, 1) + real(2, 1) + real(3, 1))
corners = [(0, 0, 0), (0, .001, 0), (.001, 0, 0)]
node = num(1, 0) + data(2, b'#Body') + data(3, b'') + still + num(6, 3)
for name, rows in ((b'position', corners), (b'normal', [(0, 0, -1)] * 3), (b'tangent', [(1, 0, 0, -1)] * 3), (b'color', [(1, 1, 1, 1)] * 3), (b'uv0', [(0, 0)] * 3), (b'uv1', [(0, 0)] * 3)): node += data(7, prop(name, rows))
node += data(8, data(1, bytes((0, 1, 2))) + data(2, b'BeaverAdult'))
frame = data(1, prop(b'offset', [(0, 0, 0)] * 3)) + data(1, prop(b'rotation', [(0, 0, 0, 1)] * 3))
node += data(9, data(1, b'Blank_idle') + real(2, 24) + num(3, 3) + data(4, frame) * 2)
root = num(1, -1) + data(2, b'Blank') + data(3, b'') + still
out = pathlib.Path(__file__).parent.parent / 'mod' / 'BeaverKit' / 'Blank.Model.timbermesh'
out.write_bytes(zlib.compress(data(3, root) + data(3, node), 6))
