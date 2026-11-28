"""스키마 없이 protobuf 바이트를 (필드 번호, 값) 목록으로 푼다. Antigravity 대화 DB 해석용.

길이 구분 필드는 하위 메시지로 풀어 보고, 실패하면 UTF-8 문자열(앞 MAX_TEXT자), 그것도 아니면 ('bytes', 길이)로 둔다.
"""
MAX_TEXT = 300


def varint(b, i):
    r = 0
    s = 0
    while True:
        x = b[i]
        i += 1
        r |= (x & 0x7f) << s
        s += 7
        if x < 0x80:
            return r, i


def parse(b, depth=0, maxd=6):
    out = []
    i = 0
    try:
        while i < len(b):
            k, i = varint(b, i)
            f = k >> 3
            t = k & 7
            if f == 0:
                return None
            if t == 0:
                v, i = varint(b, i)
                out.append((f, v))
            elif t == 1:
                out.append((f, int.from_bytes(b[i:i + 8], 'little')))
                i += 8
            elif t == 5:
                out.append((f, int.from_bytes(b[i:i + 4], 'little')))
                i += 4
            elif t == 2:
                n, i = varint(b, i)
                sub = b[i:i + n]
                i += n
                if i > len(b):
                    return None
                p = parse(sub, depth + 1) if depth < maxd and n > 0 else None
                if p:
                    out.append((f, p))
                else:
                    try:
                        out.append((f, sub.decode('utf-8')[:MAX_TEXT]))
                    except UnicodeDecodeError:
                        out.append((f, ('bytes', n)))
            else:
                return None
    except Exception:
        return None
    return out


def field(msg, num):
    """parse 결과에서 첫 번째 num 필드 값. 없거나 msg가 목록이 아니면 None."""
    if not isinstance(msg, list):
        return None
    for k, v in msg:
        if k == num:
            return v
    return None
