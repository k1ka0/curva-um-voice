"""Gera o icone do Curva Um Voice (curvaumvoice.ico + logomark.png + preview).

Uso: python tools/make_icon.py
Desenha em 1024 px e reduz por LANCZOS para cada tamanho do .ico.
"""
from pathlib import Path
from PIL import Image, ImageDraw, ImageFilter, ImageFont

ROOT = Path(__file__).resolve().parent.parent
ASSETS = ROOT / "src" / "iRacingAssist.Desktop" / "Assets"
S = 1024
OUT_ICO = ASSETS / "curvaumvoice.ico"
OUT_PNG = ASSETS / "logomark.png"
OUT_PREVIEW = ROOT / "dist" / "icone-preview.png"

RED_TOP = (255, 76, 58)
RED_BOTTOM = (196, 0, 0)
BG_TOP = (30, 37, 54)
BG_BOTTOM = (10, 13, 19)


def rounded_mask(size: int, radius: int) -> Image.Image:
    m = Image.new("L", (size, size), 0)
    ImageDraw.Draw(m).rounded_rectangle([0, 0, size - 1, size - 1], radius=radius, fill=255)
    return m


def vgrad(top, bottom, size: int = S) -> Image.Image:
    g = Image.new("RGB", (size, size))
    d = ImageDraw.Draw(g)
    for y in range(size):
        t = y / (size - 1)
        d.line([(0, y), (size, y)], fill=tuple(int(a + (b - a) * t) for a, b in zip(top, bottom)))
    return g


def build() -> Image.Image:
    mask = rounded_mask(S, 232)
    img = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    img.paste(vgrad(BG_TOP, BG_BOTTOM), (0, 0), mask)

    # brilho suave no topo + borda
    overlay = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    od = ImageDraw.Draw(overlay)
    od.rounded_rectangle([10, 10, S - 11, S - 11], radius=222, outline=(64, 74, 96, 255), width=10)
    od.ellipse([-260, -380, S + 260, 340], fill=(255, 255, 255, 14))
    overlay.putalpha(Image.composite(overlay.getchannel("A"), Image.new("L", (S, S), 0), mask))
    img = Image.alpha_composite(img, overlay)

    # o "1" (Segoe UI Black) com gradiente vermelho e sombra
    font = ImageFont.truetype("C:/Windows/Fonts/seguibl.ttf", 820)
    glyph_mask = Image.new("L", (S, S), 0)
    gd = ImageDraw.Draw(glyph_mask)
    bbox = gd.textbbox((0, 0), "1", font=font)
    gw, gh = bbox[2] - bbox[0], bbox[3] - bbox[1]
    gx = 150 - bbox[0] + (500 - gw) // 2
    gy = (S - gh) // 2 - bbox[1] - 6
    gd.text((gx, gy), "1", font=font, fill=255)

    shadow = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    sh = glyph_mask.filter(ImageFilter.GaussianBlur(22))
    shadow.putalpha(sh.point(lambda v: int(v * 0.55)))
    shadow = Image.alpha_composite(Image.new("RGBA", (S, S), (0, 0, 0, 0)), Image.composite(shadow, Image.new("RGBA", (S, S), (0, 0, 0, 0)), mask))
    img = Image.alpha_composite(img, ImageChops_offset(shadow, 0, 18))

    red = vgrad(RED_TOP, RED_BOTTOM)
    red_layer = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    red_layer.paste(red, (0, 0), glyph_mask)
    img = Image.alpha_composite(img, red_layer)

    # barras de voz (brancas) a direita, com pontas arredondadas
    bars = [(724, 150), (812, 300), (900, 210)]
    wave = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    wd = ImageDraw.Draw(wave)
    cy = S // 2 + 10
    for cx, h in bars:
        wd.rounded_rectangle([cx - 32, cy - h // 2, cx + 32, cy + h // 2], radius=32, fill=(241, 245, 249, 255))
    img = Image.alpha_composite(img, wave)

    # faixa vermelha embaixo (linha de largada/velocidade)
    stripe = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    sd = ImageDraw.Draw(stripe)
    sd.rounded_rectangle([120, 852, S - 120, 892], radius=20, fill=(225, 6, 0, 255))
    img = Image.alpha_composite(img, stripe)
    return img


def ImageChops_offset(im: Image.Image, dx: int, dy: int) -> Image.Image:
    from PIL import ImageChops
    return ImageChops.offset(im, dx, dy)


def main() -> None:
    ASSETS.mkdir(parents=True, exist_ok=True)
    OUT_PREVIEW.parent.mkdir(parents=True, exist_ok=True)
    big = build()
    big.resize((512, 512), Image.LANCZOS).save(OUT_PREVIEW)
    sizes = [16, 20, 24, 32, 40, 48, 64, 128, 256]
    big.save(OUT_ICO, format="ICO", sizes=[(s, s) for s in sizes])
    big.resize((96, 96), Image.LANCZOS).save(OUT_PNG)
    print(f"ico: {OUT_ICO} ({OUT_ICO.stat().st_size} bytes), png: {OUT_PNG}, preview: {OUT_PREVIEW}")


if __name__ == "__main__":
    main()
