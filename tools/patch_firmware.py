"""Исправляет прошивку VG-STC2000 для Windows и записывает отличия в src/firmware.patch.

python tools/patch_firmware.py firmware/raptor_firmware.img firmware/raptor_patched.img

Самой прошивки в проекте нет, она принадлежит Samsung. Установщик скачивает её и применяет патч.

Камера описывает частоту MJPEG и H.264 диапазоном 1-30 кадр/с с шагом 100 нс.
Служба камер Windows перебирает миллионы вариантов и падает.
Меняем диапазон на 15-30 кадр/с с шагом 333333, то есть ровно два значения.

Ещё исправляет диод у объектива (GPIO 4). Прошивка включает его при событии от компьютера,
но после запуска видео диод гаснет и сам не возвращается, пока не придёт следующая команда.
Главный цикл раз в 500 мс, если событий нет, вызывает проверку матрицы. После неё теперь
вызывается та же функция диода с тем же условием, что и в обработчике событий.
"""
import hashlib, os, struct, sys, zlib
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import lzo1x

ORIGINAL = '87577a22b9438c7487b6813be4c13a2e7102423cd0ad095097947d788ee4bdae'
IMAGE = 0x173e8          # начало сжатого образа, в камере это адрес 0x01000000
OLD = struct.pack('<III', 333333, 10000000, 1)
NEW = struct.pack('<III', 333333, 666666, 333333)


def sections(b):
    o = IMAGE
    while True:
        h = struct.unpack_from('>6I', b, o)  # тип, адрес, длина, источник, сумма, следующий
        yield o, h
        if h[5] <= 0x01000000: return
        o = h[5] - 0x01000000 + IMAGE


def unpack(b, o, h):
    d, end = lzo1x.decompress(b, o + 24)
    assert end - o - 24 == h[2] and zlib.adler32(d, 0) == h[4], f'блок {o:#x} повреждён'
    return d


LED_CODE = 0xd5acc       # место функции платы, которой в камере нет
LED = bytes.fromhex(
    '5fe4 df60 ffcf 000c97e4 0000'         # проверка матрицы, как раньше
    'ffbc 001a03a8 b381 0421'              # r28 = указатель на копию состояния, r1 = 1 (запущено)
    'b001 3c01 e00c 04a1'                  # видео 0 идёт: включить
    'fe00 0020 3c01 e007 0000'             # видео 1
    'fe00 003f 3c01 e002 0000'             # звук
    '04a0 ffcf 000d5470 0480'              # led(0, r5)
    'bf60 fcdb 4fe4 0000'.replace(' ', ''))
LED_CALL, LED_OLD = 0x21928, 0xc97e4       # вызов проверки матрицы в главном цикле


def read(mem, a, n):
    for base, d in reversed(mem):
        if base <= a and a + n <= base + len(d): return d[a - base:a - base + n]
    raise ValueError(hex(a))


def add_sections(b, patches):
    """Добавляет в цепочку блоков маленькие блоки, которые ложатся поверх уже распакованных."""
    parts = list(sections(b)); last = parts[-1][0]; src = last - IMAGE + 0x01000000; blob = b''
    for a, new in patches:
        assert a % 4 == 0 and len(new) % 4 == 0 and 4 <= len(new) <= 200
        z = bytes([17 + len(new)]) + new + b'\x11\0\0'  # LZO: одни литералы и конец
        body = z.ljust((len(z) + 3) // 4 * 4, b'\0'); at = src + len(blob) + 24
        blob += struct.pack('>6I', 0x01000002, a, len(z), at, zlib.adler32(new, 0), at + len(body)) + body
    r = bytearray(b[:last] + blob + b[last:])
    struct.pack_into('>I', r, IMAGE - 12, struct.unpack_from('>I', b, IMAGE - 12)[0] + len(blob))
    struct.pack_into('>I', r, 12, len(r) - 64)
    return r


def make_patch(a, b):
    """Записи: int32 откуда, int32 длина; откуда = -1 означает новые байты сразу после записи."""
    shift = len(b) - len(a); tail = 0
    while a[-1 - tail] == b[-1 - tail]: tail += 1
    same = lambda i: i < len(b) - tail and i < len(a) and a[i] == b[i]
    ops = []; i = 0; end = len(b) - tail
    while i < end:
        j = i
        while j < end and same(j): j += 1
        if j - i >= 12: ops.append((i, j - i, b'')); i = j; continue
        j = max(j, i + 1)
        if ops and ops[-1][0] < 0: d = ops.pop()[2] + b[i:j]
        else: d = b[i:j]
        ops.append((-1, len(d), d)); i = j
    ops.append((end - shift, tail, b''))
    out = b''.join(struct.pack('<ii', f, n) + d for f, n, d in ops)
    assert b''.join(d if f < 0 else a[f:f + n] for f, n, d in ops) == b
    return out


def main(src, dst):
    original = open(src, 'rb').read(); b = bytearray(original)
    assert hashlib.sha256(b).hexdigest() == ORIGINAL, 'неизвестная версия прошивки'
    before = {o: unpack(b, o, h) for o, h in sections(b) if h[0] == 0x01000002}
    o = IMAGE; h = struct.unpack_from('>6I', b, o)
    assert before[o].count(OLD) == 9
    new = before[o].replace(OLD, NEW)
    # перепаковываем только участок с дескрипторами, остальной поток остаётся заводским
    body = bytes(b[o + 24:o + 24 + h[2]])
    cuts = lzo1x.tokens(body, 0)
    lo = max(x for x in cuts if x <= 0x25a00)
    for hi in sorted(x for x in cuts if x >= 0x26d80)[:12]:
        r = lzo1x.encode(new, lo, hi)
        if r: break
    middle, lits = r
    head = bytearray(body[:cuts[lo][0]]); head[cuts[lo][1]] |= lits
    print(f'участок {lo:#x}-{hi:#x}: было {cuts[hi][0] - cuts[lo][0]}, стало {len(middle)}')
    packed = bytes(head) + middle + body[cuts[hi][0]:]
    assert lzo1x.decompress(packed)[0] == new, 'перепаковка исказила данные'
    room = h[5] - h[3]
    print(f'сжато: было {h[2]}, стало {len(packed)}, место {room}')
    assert len(packed) <= room, 'не помещается'
    b[o + 24:o + 24 + room] = packed.ljust(room, b'\0')
    struct.pack_into('>I', b, o + 8, len(packed))
    struct.pack_into('>I', b, o + 16, zlib.adler32(new, 0))
    # контроль: меняются только 9 диапазонов, остальные блоки прежние
    for p, q in sections(b):
        if q[0] == 0x01000002: assert unpack(b, p, q) == (new if p == o else before[p])
    diff = [i for i, (x, y) in enumerate(zip(before[o], new)) if x != y]
    assert len(new) == len(before[o]) and len(diff) <= 9 * 8
    print('изменено байт в распакованном блоке:', len(diff))


    mem = [(q[1], unpack(b, p, q)) for p, q in sections(b) if q[0] == 0x01000002]
    assert read(mem, LED_CALL - 2, 6) == b'\xff\xcf' + struct.pack('>I', LED_OLD)
    b = add_sections(b, [(LED_CODE, LED), (LED_CALL, struct.pack('>I', LED_CODE))])
    got = [(q[1], unpack(b, p, q)) for p, q in sections(b) if q[0] == 0x01000002]
    assert got[:len(mem)] == mem and read(got, LED_CODE, len(LED)) == LED
    assert read(got, LED_CALL, 4) == struct.pack('>I', LED_CODE)
    struct.pack_into('>I', b, 24, zlib.crc32(b[64:])); struct.pack_into('>I', b, 4, 0)
    struct.pack_into('>I', b, 4, zlib.crc32(b[:64]))
    open(dst, 'wb').write(b)
    patch = make_patch(original, bytes(b))
    open(os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'src', 'firmware.patch'), 'wb').write(patch)
    print('патч, байт:', len(patch))
    print('SHA-256 результата:', hashlib.sha256(b).hexdigest())


main(*sys.argv[1:3])
