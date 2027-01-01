"""Распаковка и упаковка LZO1X."""
class Bad(Exception): pass

def decompress(s, ip=0, limit=1 << 26):
    """Возвращает (данные, позиция после потока)."""
    out = bytearray(); n = len(s)
    def ext(ip, base):
        t = 0
        while True:
            if ip >= n: raise Bad('eof')
            c = s[ip]; ip += 1
            if c: return t + base + c, ip
            t += 255
            if t > limit: raise Bad('len')
    def lit(ip, k):
        if ip + k > n: raise Bad('eof')
        out.extend(s[ip:ip + k]); return ip + k
    def match(d, k):
        p = len(out) - d
        if p < 0: raise Bad('dist')
        if d >= k: out.extend(out[p:p + k])
        else:
            pat = bytes(out[p:]); out.extend((pat * (k // d + 1))[:k])
    state = 0
    if s[ip] > 17:
        t = s[ip] - 17; ip = lit(ip + 1, t); state = t if t < 4 else 4
    while True:
        if ip + 3 > n: raise Bad('eof')
        t = s[ip]; ip += 1
        if t < 16:
            if state == 0:
                if t == 0: t, ip = ext(ip, 15)
                ip = lit(ip, t + 3); state = 4; continue
            b = s[ip]; ip += 1
            if state == 4: match((b << 2) + (t >> 2) + 2049, 3)
            else: match((b << 2) + (t >> 2) + 1, 2)
            nxt = t & 3
        elif t >= 64:
            b = s[ip]; ip += 1
            match((b << 3) + ((t >> 2) & 7) + 1, (t >> 5) + 1); nxt = t & 3
        elif t >= 32:
            k = t & 31
            if k == 0: k, ip = ext(ip, 31)
            w = s[ip] | s[ip + 1] << 8; ip += 2
            match((w >> 2) + 1, k + 2); nxt = w & 3
        else:
            k = t & 7
            if k == 0: k, ip = ext(ip, 7)
            w = s[ip] | s[ip + 1] << 8; ip += 2
            d = ((t & 8) << 11) + (w >> 2)
            if d == 0:
                if k != 1: raise Bad('end')
                return bytes(out), ip
            match(d + 16384, k + 2); nxt = w & 3
        ip = lit(ip, nxt); state = nxt
        if len(out) > limit: raise Bad('limit')



def tokens(s, ip):
    """Границы, где поток можно разрезать: {позиция в данных: (позиция в потоке, индекс байта с битами литералов)}."""
    cuts = {}; op = 0; state = 0

    def ext(ip, base):
        t = 0
        while s[ip] == 0: t += 255; ip += 1
        return t + base + s[ip], ip + 1

    if s[ip] > 17:
        t = s[ip] - 17; ip += 1 + t; op = t; state = min(t, 4)
    while True:
        a = ip; t = s[ip]; ip += 1
        if t < 16 and state == 0:
            if t == 0: t, ip = ext(ip, 15)
            ip += t + 3; op += t + 3; state = 4; continue
        bits = a
        if t < 16: ip += 1; k = 3 if state == 4 else 2
        elif t >= 64: ip += 1; k = (t >> 5) + 1
        else:
            m = 31 if t >= 32 else 7
            k = t & m
            if k == 0: k, ip = ext(ip, m)
            bits = ip; w = s[ip] | s[ip + 1] << 8; ip += 2; k += 2
            if m == 7 and not t & 8 and w >> 2 == 0: return cuts
        op += k; state = s[bits] & 3
        if state == 0: cuts[op] = (ip, bits)
        ip += state; op += state


def encode(d, start, end):
    """Оптимально кодирует d[start:end], считая d[:start] уже распакованным.

    Возвращает (байты, число литералов 0-3, которое надо вписать в предыдущее совпадение).
    """
    INF = 1 << 30
    near, far = {}, {}
    for p in range(max(0, start - 49151), start):
        near.setdefault(d[p:p + 2], []).append(p); far.setdefault(d[p:p + 4], []).append(p)

    def options(p):
        """Кратчайшее расстояние для каждой длины совпадения."""
        top = end - p; res = {}; best = 1
        def scan(chain, reach, cap):
            nonlocal best
            for q in reversed(chain):
                if p - q > reach or best >= top: return
                if best > 1 and d[q:q + best] != d[p:p + best]: continue
                k = best
                while k < top and d[q + k] == d[p + k]: k += 1
                for x in range(best + 1, k + 1): res[x] = p - q
                best = max(best, k)
                if best >= cap: return
        scan(near.get(d[p:p + 2], ()), 3072, INF)
        scan(far.get(d[p:p + 4], ()), 49151, INF)
        return res

    def price(k, dist, cls):
        if k == 2: return 2 if cls == 1 and dist <= 1024 else INF
        if k <= 8 and dist <= 2048: return 2
        if k == 3 and cls == 2 and 2049 <= dist <= 3072: return 2
        if dist <= 16384: return 3 + (0 if k <= 33 else 1 + (k - 34) // 255)
        return 3 + (0 if k <= 9 else 1 + (k - 10) // 255)

    size = end - start
    after = [INF] * (size + 1); after[0] = 0; back = [None] * (size + 1)
    runs = [[(INF, 0)] * 3 for _ in range(size + 1)]  # лучший путь до позиции: без литералов, 1-3, от 4
    for i in range(size):
        p = start + i
        if after[i] < INF:
            for n in range(0, min(273, size - i) + 1):
                cls = 0 if n == 0 else 1 if n <= 3 else 2
                c = after[i] + n + (cls == 2) + (n > 18)
                if c < runs[i + n][cls][0]: runs[i + n][cls] = (c, n)
        for k, dist in options(p).items():
            for cls in range(3):
                c0, n = runs[i][cls]
                if c0 < INF:
                    c = c0 + price(k, dist, cls)
                    if c < after[i + k]: after[i + k] = c; back[i + k] = (i, k, dist, cls, n)
        near.setdefault(d[p:p + 2], []).append(p); far.setdefault(d[p:p + 4], []).append(p)
    if back[size] is None: return None  # участок нельзя закончить совпадением
    path = []; i = size
    while i:
        j, k, dist, cls, n = back[i]; path.append((start + j, k, dist, cls, n)); i = j - n
    out = bytearray(); last = None; first = 0
    def ext(k):
        while k > 255: out.append(0); k -= 255
        out.append(k)
    for p, k, dist, cls, n in reversed(path):
        if cls == 1:
            if last is None: first = n
            else: out[last] |= n
        elif cls == 2:
            if n <= 18: out.append(n - 3)
            else: out.append(0); ext(n - 18)
        out += d[p - n:p]; m = dist - 1; last = len(out)
        if k == 2: out += bytes([(m & 3) << 2, m >> 2])
        elif k <= 8 and dist <= 2048: out += bytes([(k - 1) << 5 | (m & 7) << 2, m >> 3])
        elif k == 3 and cls == 2 and 2049 <= dist <= 3072: m = dist - 2049; out += bytes([(m & 3) << 2, m >> 2])
        else:
            hi = 32; lim = 31
            if dist > 16384: m = dist - 16384; hi = 16 | (m & 0x4000) >> 11; m &= 0x3fff; lim = 7
            if k - 2 <= lim: out.append(hi | k - 2)
            else: out.append(hi); ext(k - 2 - lim)
            last = len(out); out += bytes([(m << 2) & 255, m >> 6])
    return bytes(out), first
