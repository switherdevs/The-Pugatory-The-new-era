import struct, sys, io

def read_cmap(path):
    data = open(path, 'rb').read()
    numTables = struct.unpack('>H', data[4:6])[0]
    cmap_off = None
    for i in range(numTables):
        rec = data[12 + i * 16: 12 + (i + 1) * 16]
        tag = rec[0:4]
        off, length = struct.unpack('>II', rec[8:16])
        if tag == b'cmap':
            cmap_off = off
            cmap_len = length
            break
    if cmap_off is None:
        return set()
    version, nsub = struct.unpack('>HH', data[cmap_off:cmap_off + 4])
    cps = set()
    for i in range(nsub):
        pid, eid, sub_off = struct.unpack('>HHI', data[cmap_off + 4 + i * 8: cmap_off + 12 + i * 8])
        p = cmap_off + sub_off
        fmt = struct.unpack('>H', data[p:p + 2])[0]
        if fmt == 4:
            length, lang, segX2 = struct.unpack('>HHH', data[p + 2:p + 8])
            seg = segX2 // 2
            end = struct.unpack('>%dH' % seg, data[p + 14: p + 14 + segX2])
            start = struct.unpack('>%dH' % seg, data[p + 16 + segX2: p + 16 + 2 * segX2])
            delta = struct.unpack('>%dh' % seg, data[p + 16 + 2 * segX2: p + 16 + 3 * segX2])
            ro_base = p + 16 + 3 * segX2
            ro = struct.unpack('>%dH' % seg, data[ro_base: ro_base + segX2])
            for s in range(seg):
                if start[s] == 0xFFFF:
                    continue
                for c in range(start[s], min(end[s], 0xFFFE) + 1):
                    if ro[s] == 0:
                        g = (c + delta[s]) & 0xFFFF
                    else:
                        gp = ro_base + s * 2 + ro[s] + (c - start[s]) * 2
                        g = struct.unpack('>H', data[gp:gp + 2])[0]
                        if g:
                            g = (g + delta[s]) & 0xFFFF
                    if g:
                        cps.add(c)
        elif fmt == 12:
            ngroups = struct.unpack('>I', data[p + 12:p + 16])[0]
            for g in range(ngroups):
                sc, ec, sg = struct.unpack('>III', data[p + 16 + g * 12: p + 16 + (g + 1) * 12])
                for c in range(sc, ec + 1):
                    cps.add(c)
    return cps

VIET = "ạảãàáâầấậẩẫăằắặẳẵèéẹẻẽêềếệểễìíịỉĩòóọỏõôồốộổỗơờớợởỡùúụủũưừứựửữỳýỵỷỹđ"
VIET_UP = VIET.upper() + "Đ"
ALL = sorted(set(VIET + VIET_UP + "ĂÂĐÊÔƠƯăâđêôơưẠẢÃÀÁẤẦẨẪẬẮẰẲẴẶẸẺẼẾỀỂỄỆỈỊỌỎỐỒỔỖỘỚỜỞỠỢỤỦỨỪỬỮỰỴỶỸ"))

for path in sys.argv[1:]:
    cps = read_cmap(path)
    missing = [c for c in ALL if ord(c) not in cps]
    print("%s | glyphs=%d | missingVI=%d %s" % (path.split('\\')[-1], len(cps), len(missing), ",".join("U+%04X" % ord(c) for c in missing)))
