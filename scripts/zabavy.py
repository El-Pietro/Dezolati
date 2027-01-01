#!/usr/bin/env python3
"""
Zábavy kapel (GitHub Action zabavy.yml): stáhne weby kapel (scripts/kapely.json), vytáhne termíny
(datum, čas, místo, akce), místa převede na souřadnice (OpenStreetMap Nominatim, výsledky si pamatuje
v zabavy-geo.json) a zapíše zabavy.json pro appku: { updated, events: [ {band, date, time, place, name, lat, lon, url} ] }.
Každá kapela má „mode“ podle toho, jak má web udělaný. Kapela, která nic nevrátí, se jen zaloguje.
"""
import json, re, sys, time, datetime, unicodedata, urllib.request, urllib.parse
from bs4 import BeautifulSoup

UA = "Dezolati/1.0 (https://github.com/El-Pietro/Dezolati; zabavy)"
TODAY = datetime.date.today()
MONTHS = {"leden": 1, "ledna": 1, "unor": 2, "unora": 2, "brezen": 3, "brezna": 3, "duben": 4, "dubna": 4,
          "kveten": 5, "kvetna": 5, "cerven": 6, "cervna": 6, "cervenec": 7, "cervence": 7, "srpen": 8, "srpna": 8,
          "zari": 9, "rijen": 10, "rijna": 10, "listopad": 11, "listopadu": 11, "prosinec": 12, "prosince": 12}

def plain(s):
    return "".join(c for c in unicodedata.normalize("NFD", s or "") if unicodedata.category(c) != "Mn").lower()

def clean(s):
    return re.sub(r"\s+", " ", (s or "").replace("\xa0", " ")).strip(" -–|,")

def fetch(url):
    req = urllib.request.Request(url, headers={"User-Agent": "Mozilla/5.0 " + UA})
    with urllib.request.urlopen(req, timeout=30) as r:
        raw = r.read()
    for enc in ("utf-8", "cp1250", "iso-8859-2"):
        try:
            return raw.decode(enc)
        except UnicodeDecodeError:
            pass
    return raw.decode("utf-8", "replace")

def soup(html):
    s = BeautifulSoup(html, "html.parser")
    for t in s(["script", "style", "noscript"]):
        t.decompose()
    return s

def year_for(day, month, hint=None):
    """Rok k datu bez roku: hint (nadpis měsíce), jinak nejbližší budoucí."""
    if hint:
        return hint
    y = TODAY.year
    try:
        d = datetime.date(y, month, day)
    except ValueError:
        return y
    return y + 1 if d < TODAY - datetime.timedelta(days=60) else y

def mk(day, month, year):
    try:
        return datetime.date(year, month, day)
    except ValueError:
        return None

TIME_RE = re.compile(r"\b([01]?\d|2[0-3]):([0-5]\d)\b")

def find_time(s):
    m = TIME_RE.search(s or "")
    return f"{int(m.group(1))}:{m.group(2)}" if m else None

# ---------------- jednotlivé druhy webů ----------------

def parse_table(html, cfg):
    """Tabulka po řádcích: datum (d.m.yyyy) v jedné buňce, místo / akce / čas podle sloupců (cfg place, name, time)."""
    out = []
    for tr in soup(html).find_all("tr"):
        cells = [clean(td.get_text(" ")) for td in tr.find_all(["td", "th"])]
        row = " | ".join(cells)
        m = re.search(r"\b(\d{1,2})\.\s*(\d{1,2})\.\s*(\d{4})?", row)
        if not m:
            continue
        d, mo = int(m.group(1)), int(m.group(2))
        y = int(m.group(3)) if m.group(3) else year_for(d, mo)
        date = mk(d, mo, y)
        if not date:
            continue
        get = lambda k: clean(cells[cfg[k]]) if k in cfg and cfg[k] < len(cells) else None
        out.append({"date": date, "time": find_time(get("time") or row), "place": get("place"), "name": get("name")})
    return out

def parse_prorock(html, cfg):
    """Prorock: po měsících tabulka, vlevo data „So 23.01.“ pod sebou (br), vpravo „Místo - akce“ pod sebou."""
    out = []
    for table in soup(html).find_all("table"):
        hint = None
        h = re.search(r"(20\d{2})", table.get_text(" "))
        if h:
            hint = int(h.group(1))
        for tr in table.find_all("tr"):
            tds = tr.find_all("td")
            if len(tds) < 2:
                continue
            split = lambda td: [clean(x) for x in td.get_text("\n").split("\n") if clean(x)]
            dates, texts = split(tds[0]), split(tds[1])
            if not dates or len(dates) != len(texts):
                continue
            for dt, tx in zip(dates, texts):
                m = re.search(r"(\d{1,2})\.\s*(\d{1,2})\.", dt)
                if not m:
                    continue
                d, mo = int(m.group(1)), int(m.group(2))
                date = mk(d, mo, year_for(d, mo, hint))
                if not date:
                    continue
                place, _, name = tx.partition(" - ")
                out.append(fix_order({"date": date, "time": find_time(tx), "place": clean(place), "name": clean(name) or None}))
    return out

def parse_lines(html, cfg):
    """Tandem a spol.: řádky „8. leden - Myslivecký ples - Senožaty“ (rok z cfg['year'] nebo z adresy)."""
    out = []
    text = soup(html).get_text("\n")
    year = cfg.get("year")
    for line in (clean(l) for l in text.split("\n")):
        m = re.match(r"^(\d{1,2})\.\s*([A-Za-zÀ-ž]+)\s*[-–]\s*(.+)$", line)
        if not m:
            continue
        mo = MONTHS.get(plain(m.group(2)))
        if not mo:
            continue
        d = int(m.group(1))
        date = mk(d, mo, year or year_for(d, mo))
        if not date:
            continue
        parts = [clean(p) for p in re.split(r"\s[-–]\s", m.group(3)) if clean(p)]
        name, place = (parts[0], parts[-1]) if len(parts) >= 2 else (parts[0], None)
        out.append(fix_order({"date": date, "time": find_time(line), "place": place, "name": name}))
    return out

def parse_emergency(html, cfg):
    """Emergency: bloky „23 / 01 2027“, nadpis místa, název akce, „Začátek: 20:00 Místo - sál“."""
    out = []
    lines = [clean(l) for l in soup(html).get_text("\n").split("\n") if clean(l)]
    i = 0
    while i < len(lines):
        joined = " ".join(lines[i:i + 3])
        m = re.match(r"^(\d{1,2})\s*(\d{2})\s*(20\d{2})\b", joined.replace(" ", " "))
        if m and re.fullmatch(r"\d{1,2}", lines[i]):
            d, mo, y = int(m.group(1)), int(m.group(2)), int(m.group(3))
            date = mk(d, mo, y)
            rest = [l for l in lines[i + 1:i + 9] if not re.fullmatch(r"[\d ]+", l) and l.lower() != "více"]
            start = next((l for l in rest if l.lower().startswith("začátek")), "")
            place = rest[0] if rest else None
            name = rest[1] if len(rest) > 1 and not rest[1].lower().startswith("začátek") else None
            if date:
                out.append({"date": date, "time": find_time(start), "place": place, "name": name})
            i += 3
            continue
        i += 1
    return out

# ---------------- termíny jako obrázek (Akcent) → OCR ----------------

DOW = {"po": 0, "ut": 1, "st": 2, "ct": 3, "pa": 4, "so": 5, "ne": 6}

def ocr_rows(png_path, lang):
    """Tesseract (TSV) → řádky: [(slova se souřadnicí x-středu 0–1)]."""
    import subprocess, csv, io
    tsv = subprocess.run(["tesseract", png_path, "-", "--psm", "6", "-l", lang, "tsv"], capture_output=True, text=True).stdout
    rows, width = {}, None
    for r in csv.DictReader(io.StringIO(tsv), delimiter="\t"):
        if r["level"] == "1":
            width = float(r["width"])
        if r["level"] != "5" or not r["text"].strip() or not width:
            continue
        key = (r["block_num"], r["par_num"], r["line_num"])
        rows.setdefault(key, []).append(((float(r["left"]) + float(r["width"]) / 2) / width, r["text"].strip()))
    return [sorted(v) for _, v in sorted(rows.items())]

def parse_image(html, cfg):
    """
    Obrázek s tabulkou Datum | Místo | Typ (Akcent): najít <img> podle cfg['img'], OCR při několika prazích,
    řádek platí jen když den v týdnu (pá/so…) sedí k datu – tím se odfiltrují špatně přečtené číslice.
    Sloupce podle polohy slov (cfg['cols'] = hranice datum|místo a místo|typ, podíl šířky).
    """
    import tempfile
    from PIL import Image
    s = soup(html)
    img = next((i for i in s.find_all("img") if cfg["img"] in (i.get("src") or "")), None)
    if not img:
        return []
    src = urllib.parse.urljoin(cfg["base"], img["src"])
    req = urllib.request.Request(src, headers={"User-Agent": "Mozilla/5.0 " + UA})
    with urllib.request.urlopen(req, timeout=30) as r, tempfile.NamedTemporaryFile(suffix=".img", delete=False) as f:
        f.write(r.read())
        path = f.name
    c1, c2 = cfg.get("cols", [0.18, 0.66])
    votes = {}   # datum → [(místo, typ)]
    base = Image.open(path).convert("L")
    for th in (90, 110, 130):
        im = base.resize((base.width * 4, base.height * 4), Image.LANCZOS).point(lambda p: 255 if p > th else 0)
        png = path + f".{th}.png"
        im.save(png)
        for words in ocr_rows(png, cfg.get("lang", "ces+eng")):
            date_txt = " ".join(w for x, w in words if x < c1)
            m = re.search(r"([a-zA-Zá-ž]{2})\W*([0-9Zz]{1,2})\s*\.\s*([0-9]{1,2})\s*\.", date_txt)
            if not m:
                continue
            dow = DOW.get(plain(m.group(1))[:2])
            d, mo = int(m.group(2).replace("Z", "2").replace("z", "2")), int(m.group(3))
            date = mk(d, mo, year_for(d, mo))
            if not date or dow is None or date.weekday() != dow:
                continue
            place = clean(" ".join(w for x, w in words if c1 <= x < c2))
            typ = clean(" ".join(w for x, w in words if x >= c2))
            votes.setdefault(date, []).append((place, typ))
    out = []
    for date, vs in sorted(votes.items()):
        place = max(set(v[0] for v in vs), key=lambda p: (sum(1 for v in vs if v[0] == p), len(p)))
        typ = max(set(v[1] for v in vs), key=lambda p: (sum(1 for v in vs if v[1] == p), len(p)))
        out.append({"date": date, "time": None, "place": place or None, "name": typ or None, "ocr": True})
    return out

PARSERS = {"image": parse_image, "table": parse_table, "prorock": parse_prorock, "lines": parse_lines, "emergency": parse_emergency}

EVENT_WORDS = ("ples", "zabav", "bal", "pout", "hody", "tancovack", "festival", "fest", "masopust", "silvestr",
               "basy", "koncert", "oslava", "vecirek", "benefic", "party", "noc", "posviceni", "dozink")

def is_event(s):
    p = plain(s)
    return any(w in p for w in EVENT_WORDS)

def fix_order(e):
    """„Benefiční ples - Paprsek Vyškov“ → místo a akce prohozené."""
    if e.get("place") and e.get("name") and is_event(e["place"]) and not is_event(e["name"]):
        e["place"], e["name"] = e["name"], e["place"]
    return e

# ---------------- místo → souřadnice ----------------

def town_of(place):
    t = re.split(r"\(|,| - | – ", place or "")[0]
    t = re.sub(r"^(KD|Sokolovna|Kulturní dům|Sál|Hotel)\s+", "", clean(t), flags=re.I)
    return clean(t)

def geocode(town, cache):
    key = plain(town)
    if not key:
        return None
    if key in cache:
        return cache[key]
    q = urllib.parse.urlencode({"q": town, "countrycodes": "cz", "format": "json", "limit": 1})
    try:
        req = urllib.request.Request("https://nominatim.openstreetmap.org/search?" + q, headers={"User-Agent": UA})
        with urllib.request.urlopen(req, timeout=20) as r:
            res = json.load(r)
        cache[key] = [round(float(res[0]["lat"]), 5), round(float(res[0]["lon"]), 5)] if res else None
    except Exception as e:
        print(f"  geokódování {town}: {e}", file=sys.stderr)
        return None
    time.sleep(1.1)   # Nominatim: max. 1 dotaz za vteřinu
    return cache[key]

def main(cfg_path, geo_path, out_path):
    bands = json.load(open(cfg_path, encoding="utf-8"))
    try:
        cache = json.load(open(geo_path, encoding="utf-8"))
    except Exception:
        cache = {}
    events = []
    for b in bands:
        found = []
        for url in b["urls"]:
            try:
                html = fetch(url)
                cfg = dict(b.get("cfg", {}))
                cfg.setdefault("base", url)
                y = re.search(r"/(20\d{2})/?$", url)
                if y and "year" not in cfg:
                    cfg["year"] = int(y.group(1))
                found += PARSERS[b["mode"]](html, cfg)
            except Exception as e:
                print(f"{b['band']}: {url} – {e}", file=sys.stderr)
        seen = set()
        n = 0
        for e in found:
            if not e["date"] or e["date"] < TODAY or e["date"] > TODAY + datetime.timedelta(days=180):
                continue
            k = (e["date"], plain(e.get("place") or e.get("name") or ""))
            if k in seen:
                continue
            seen.add(k)
            town = town_of(e.get("place") or "")
            ll = None
            # „Paprsek Vyškov“ → zkusit celé, pak poslední a první slovo
            for cand in dict.fromkeys([town] + (town.split()[-1:] + town.split()[:1] if " " in town else [])):
                if cand and (ll := geocode(cand, cache)):
                    town = cand
                    break
            events.append({"band": b["band"], "date": e["date"].isoformat(), "time": e.get("time"),
                           "place": e.get("place"), "name": e.get("name"), "town": town or None,
                           "lat": ll[0] if ll else None, "lon": ll[1] if ll else None, "url": b["urls"][0],
                           **({"ocr": True} if e.get("ocr") else {})})
            n += 1
        print(f"{b['band']}: {n} akcí")
    events.sort(key=lambda e: (e["date"], e["band"]))
    json.dump(cache, open(geo_path, "w", encoding="utf-8"), ensure_ascii=False, indent=0)
    json.dump({"updated": datetime.datetime.now(datetime.timezone.utc).isoformat(timespec="seconds"), "events": events},
              open(out_path, "w", encoding="utf-8"), ensure_ascii=False, separators=(",", ":"))
    print(f"Celkem {len(events)} akcí → {out_path}")

if __name__ == "__main__":
    main(*sys.argv[1:4])
