import os
from PIL import Image, ImageDraw, ImageFilter, ImageFont

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
ASSETS_DIR = os.path.join(ROOT, "assets")
STORE_DIR = os.path.join(ROOT, "store-assets")
MSIX_ASSETS = os.path.join(ROOT, "store", "msix", "Assets")
DOCS_DIR = os.path.join(ROOT, "docs")

for d in (ASSETS_DIR, STORE_DIR, MSIX_ASSETS, DOCS_DIR):
    os.makedirs(d, exist_ok=True)

def draw_batchpix_icon(size):
    ss = size * 2
    img = Image.new("RGBA", (ss, ss), (14, 20, 27, 255))
    draw = ImageDraw.Draw(img)

    pad = int(ss * 0.08)
    rad = int(ss * 0.20)
    draw.rounded_rectangle(
        (pad, pad, ss - pad, ss - pad),
        radius=rad,
        fill=(18, 28, 42, 255),
        outline=(0, 229, 255, 255),
        width=max(2, int(ss * 0.032))
    )

    glow = Image.new("RGBA", (ss, ss), (0, 0, 0, 0))
    gd = ImageDraw.Draw(glow)
    gd.ellipse((int(ss * 0.18), int(ss * 0.18), int(ss * 0.82), int(ss * 0.82)), fill=(0, 229, 255, 80))
    glow = glow.filter(ImageFilter.GaussianBlur(radius=max(2, int(ss * 0.05))))
    img = Image.alpha_composite(img, glow)
    draw = ImageDraw.Draw(img)

    # Back stacked photo card
    lw = max(2, int(ss * 0.025))
    draw.rounded_rectangle(
        (int(ss * 0.28), int(ss * 0.20), int(ss * 0.78), int(ss * 0.64)),
        radius=int(ss * 0.06),
        fill=(24, 38, 56, 255),
        outline=(0, 190, 230, 180),
        width=lw
    )

    # Front photo frame
    fx1, fy1, fx2, fy2 = int(ss * 0.20), int(ss * 0.28), int(ss * 0.72), int(ss * 0.74)
    draw.rounded_rectangle(
        (fx1, fy1, fx2, fy2),
        radius=int(ss * 0.06),
        fill=(14, 24, 38, 255),
        outline=(0, 229, 255, 255),
        width=max(2, int(ss * 0.028))
    )

    # Sun + mountain vector inside front frame
    sun_r = int(ss * 0.055)
    sx, sy = int(ss * 0.34), int(ss * 0.42)
    draw.ellipse((sx - sun_r, sy - sun_r, sx + sun_r, sy + sun_r), fill=(255, 196, 48, 255))
    mtn = [
        (fx1 + int(ss * 0.04), fy2 - int(ss * 0.04)),
        (int(ss * 0.41), int(ss * 0.49)),
        (int(ss * 0.51), int(ss * 0.60)),
        (int(ss * 0.59), int(ss * 0.51)),
        (fx2 - int(ss * 0.04), fy2 - int(ss * 0.04)),
    ]
    draw.polygon(mtn, fill=(0, 229, 255, 230))

    # Emerald shrink / batch badge bottom-right
    br = int(ss * 0.145)
    bx, by = int(ss * 0.70), int(ss * 0.70)
    draw.ellipse((bx - br, by - br, bx + br, by + br), fill=(16, 185, 129, 255), outline=(14, 20, 27, 255), width=max(2, int(ss * 0.02)))
    # Downward compression chevron inside emerald badge
    aw = int(ss * 0.065)
    draw.line((bx - aw, by - int(aw * 0.35), bx, by + int(aw * 0.55)), fill=(255, 255, 255, 255), width=max(2, int(ss * 0.03)))
    draw.line((bx, by + int(aw * 0.55), bx + aw, by - int(aw * 0.35)), fill=(255, 255, 255, 255), width=max(2, int(ss * 0.03)))

    return img.resize((size, size), Image.LANCZOS)

def draw_wide_tile(w, h):
    img = Image.new("RGBA", (w, h), (14, 20, 27, 255))
    ic = draw_batchpix_icon(int(h * 0.72))
    img.paste(ic, ((w - ic.width) // 2, (h - ic.height) // 2), ic)
    return img

def render_heroes():
    w, h = 1920, 1080
    img = Image.new("RGBA", (w, h), (12, 18, 26, 255))
    draw = ImageDraw.Draw(img)
    for y in range(0, h, 8):
        t = y / float(h)
        col = (int(12 + 12 * (1 - t)), int(18 + 20 * (1 - t)), int(28 + 28 * (1 - t)), 255)
        draw.rectangle((0, y, w, y + 8), fill=col)

    glow = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    gd = ImageDraw.Draw(glow)
    gd.ellipse((w // 2 - 460, h // 2 - 300, w // 2 + 460, h // 2 + 300), fill=(0, 229, 255, 65))
    glow = glow.filter(ImageFilter.GaussianBlur(radius=42))
    img = Image.alpha_composite(img, glow)
    draw = ImageDraw.Draw(img)

    # Stacked batch photo cards visual (text-free 1920x1080 PNG for Store Super Hero art)
    for idx, (ox, oy, outline_c) in enumerate([(110, -70, (0, 175, 215, 150)), (55, -35, (0, 205, 240, 190)), (0, 0, (0, 229, 255, 255))]):
        x1, y1, x2, y2 = 520 + ox, 250 + oy, 1340 + ox, 810 + oy
        draw.rounded_rectangle((x1, y1, x2, y2), radius=28, fill=(18, 28, 42, 255), outline=outline_c, width=5)
        if idx == 2:
            draw.ellipse((x1 + 140, y1 + 110, x1 + 250, y1 + 220), fill=(255, 196, 48, 255))
            draw.polygon([(x1 + 70, y2 - 60), (x1 + 310, y1 + 250), (x1 + 470, y1 + 410), (x1 + 600, y1 + 290), (x2 - 70, y2 - 60)], fill=(0, 229, 255, 230))

    draw.ellipse((1240, 690, 1450, 900), fill=(16, 185, 129, 255), outline=(12, 18, 26, 255), width=10)
    draw.line((1305, 775, 1345, 825), fill=(255, 255, 255, 255), width=16)
    draw.line((1345, 825, 1390, 775), fill=(255, 255, 255, 255), width=16)

    img.convert("RGB").save(os.path.join(STORE_DIR, "hero-super-1920x1080.png"), format="PNG")

    promo = img.copy()
    pd = ImageDraw.Draw(promo)
    fp = next((p for p in [r"C:\Windows\Fonts\segoeuib.ttf", r"C:\Windows\Fonts\arialbd.ttf"] if os.path.exists(p)), None)
    if fp:
        f_t = ImageFont.truetype(fp, 86)
        f_s = ImageFont.truetype(fp, 32)
        ttl = "BATCHPIX BY GRAFIGROW"
        tb = pd.textbbox((0, 0), ttl, font=f_t)
        pd.text(((w - (tb[2] - tb[0])) / 2, 44), ttl, font=f_t, fill=(255, 255, 255, 255))
        sub = "OFFLINE BULK IMAGE RESIZER · WEBP COMPRESSOR · WATERMARKER"
        sb = pd.textbbox((0, 0), sub, font=f_s)
        pd.text(((w - (sb[2] - sb[0])) / 2, 945), sub, font=f_s, fill=(0, 229, 255, 255))
    promo.convert("RGB").save(os.path.join(STORE_DIR, "hero-promo-16x9.jpg"), format="JPEG", quality=93)

    soc = promo.resize((1280, 720), Image.LANCZOS).crop((0, 40, 1280, 680))
    soc.convert("RGB").save(os.path.join(DOCS_DIR, "social-banner.png"), format="PNG")
    soc.convert("RGB").save(os.path.join(STORE_DIR, "banner-1280x640.png"), format="PNG")

def main():
    ic512 = draw_batchpix_icon(512)
    ic512.save(os.path.join(ASSETS_DIR, "icon-512.png"))
    ic512.save(os.path.join(STORE_DIR, "icon-512.png"))
    ic512.save(os.path.join(ASSETS_DIR, "app.ico"), format="ICO", sizes=[(16,16),(24,24),(32,32),(48,48),(64,64),(128,128),(256,256)])
    ic512.save(os.path.join(DOCS_DIR, "favicon.ico"), format="ICO", sizes=[(16,16),(32,32),(48,48)])

    msix_map = {
        300: ("icon-300.png", None),
        50: ("logo-50.png", "StoreLogo.png"),
        44: ("tile-44.png", "Square44x44Logo.png"),
        71: ("tile-71.png", "Square71x71Logo.png"),
        150: ("tile-150.png", "Square150x150Logo.png"),
        310: ("tile-310.png", "Square310x310Logo.png"),
    }
    for sz, (fn, mfn) in msix_map.items():
        im = draw_batchpix_icon(sz)
        im.save(os.path.join(STORE_DIR, fn))
        if mfn: im.save(os.path.join(MSIX_ASSETS, mfn))

    wide = draw_wide_tile(310, 150)
    wide.save(os.path.join(STORE_DIR, "tile-wide-310x150.png"))
    wide.save(os.path.join(MSIX_ASSETS, "Wide310x150Logo.png"))
    splash = draw_wide_tile(620, 300)
    splash.save(os.path.join(STORE_DIR, "splash-620x300.png"))
    splash.save(os.path.join(MSIX_ASSETS, "SplashScreen.png"))
    render_heroes()
    print("Generated all BatchPix icons, MSIX tiles, and hero banners.")

if __name__ == "__main__":
    main()
