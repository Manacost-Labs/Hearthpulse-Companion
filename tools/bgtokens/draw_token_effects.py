"""Draw the extra Mino layers at 3x in Hearthpulse's 88 x 120 cell. Run with resvg-py 0.5.0.

Original paths, gradients and wind trails. No game files or downloaded sprites.
The rim runs through (44,20), (76,62), (44,104) and (12,62).
"""
from pathlib import Path

from resvg_py import svg_to_bytes


def draw(name, body, width=88, height=120):
    svg = f"""<svg xmlns="http://www.w3.org/2000/svg" width="{width*3}" height="{height*3}"
        viewBox="0 0 {width} {height}" stroke-linejoin="round" stroke-linecap="round">
        <defs>
          <filter id="soft" x="-50%" y="-50%" width="200%" height="200%">
            <feGaussianBlur stdDeviation="1.3"/>
          </filter>
        </defs>{body}</svg>"""
    png = svg_to_bytes(svg_string=svg)
    for project in ("App", "UI"):
        path = Path(__file__).resolve().parents[2] / "src" / f"Hearthpulse.{project}" / "Assets/BgKeywords"
        (path / f"{name}.png").write_bytes(png)


def dragon(gold):
    # The head hooks over the left rim, the folded wing fans out past the right.
    dark, mid, light, edge = (("#5a3109", "#d57815", "#fff3a0", "#ffcb41") if gold else
                              ("#281d2c", "#856769", "#fff1df", "#c5a6a2"))
    draw("dragon-golden" if gold else "dragon", f"""
    <defs>
      <linearGradient id="metal" x2=".22" y2="1">
        <stop stop-color="{dark}"/><stop offset=".18" stop-color="{edge}"/>
        <stop offset=".32" stop-color="{light}"/><stop offset=".47" stop-color="{mid}"/>
        <stop offset=".7" stop-color="{dark}"/><stop offset=".9" stop-color="{edge}"/>
        <stop offset="1" stop-color="{dark}"/>
      </linearGradient>
    </defs>
    <g fill="url(#metal)" stroke="{dark}" stroke-width="1.1">
      <path d="M47 19 Q63 8 87 30 Q80 27 80 37 L84 46 Q76 38 73 43 L68 39 Z"/>
      <path d="M50 18 Q75 18 86 41 Q71 28 54 25"/>
      <path d="M27 27 Q34 10 54 17 L64 13 59 18 Q78 28 77 57 L73 51
        L71 55 Q71 29 52 21 L51 25 48 21 Q36 19 29 29 Z"/>
      <path d="M18 37 L21 31 26 26 25 22 31 21 41 13 36 21 33 23
        Q37 31 30 31 L29 29 25 35 23 34 21 38 Z"/>
      <path d="M36 17 L44 11 42 17 M43 16 L53 12 50 17 M29 24 L28 19 34 22"/>
    </g>
    <path d="M21 32 L26 27 30 27 M27 25 L33 22 M37 19 Q44 15 50 18
      M54 19 Q70 24 74 42 M62 19 Q75 22 81 29" fill="none" stroke="{light}" stroke-width="1.1"/>
    <path d="M52 22 L55 19 M57 25 L60 22 M62 29 L65 26 M66 34 L69 31 M69 39 L72 37
      M71 44 L74 43 M72 49 L75 48" stroke="{edge}" fill="none"/>
    <path d="M24 30 L29 27 27 30 Z" fill="#ff5115" stroke="{dark}" stroke-width=".8"/>
    <circle cx="26" cy="29" r=".7" fill="#fff5a8"/>""")


def wind(mega):
    # Two opposed translucent curls with tapered strands and a diffuse wake.
    trail = """<path d="M13 86 C-1 48 24 13 49 18 C63 21 58 31 51 30
        C57 29 58 23 49 22 C24 20 8 55 13 86" />
        <path d="M8 67 Q5 33 34 19 Q10 35 8 67 M14 62 Q23 25 47 25 Q26 28 14 62"/>"""
    if mega:
        trail += """<path d="M3 63 Q2 19 39 13 Q7 24 3 63 M19 52 Q30 27 48 29 Q31 31 19 52"/>"""
    draw("wind-mega" if mega else "wind", "".join(
        f"""<g transform="rotate({angle} 44 62)" opacity="{opacity}">
        <g filter="url(#soft)" stroke="#bce9ff" stroke-width="3" fill="white" opacity=".52">{trail}</g>
        <g fill="#f3ffff">{trail}</g></g>""" for angle, opacity in [(0, .9), (180, .68)]))


def frost():
    draw("frozen", """
    <ellipse cx="44" cy="62" rx="33" ry="43" fill="#53d8ff" fill-opacity=".29" stroke="#77fcff" stroke-width="7" filter="url(#soft)"/>
    <g fill="#66cef5" fill-opacity=".68" stroke="#b7fcff" stroke-width="1.4">
      <path d="M11 70 L5 50 11 51 12 30 21 33 27 16 32 19 42 10 49 20 61 14 62 25
        76 25 74 42 83 40 77 70 71 52 64 37 50 27 33 28 21 42 Z"/>
      <path d="M16 84 L31 96 48 99 70 86 64 104 58 102 53 114 44 105 36 110 31 103 20 104 Z"/>
    </g>
    <path fill="#edffff" d="M11 51 L12 30 16 39 13 58 M27 16 L32 19 23 35
      M42 10 L42 23 33 28 M61 14 L58 30 52 23 M76 25 L72 40 67 34 M83 40 L74 60 76 45
      M31 96 L44 100 36 110 M48 101 L58 102 53 114"/>
    <path d="M12 30 L21 42 32 45 39 56 M32 45 L34 39 M74 42 L61 49 56 60 50 62 M61 49 L55 46
      M31 96 L37 81 33 74 M37 81 L43 75" stroke="#e0ffff" fill="none" opacity=".82"/>""")


def wards():
    draw("immune", """
    <defs><radialGradient id="ward"><stop stop-color="#f897ff" stop-opacity=".04"/>
      <stop offset=".71" stop-color="#d241ff" stop-opacity=".12"/>
      <stop offset=".89" stop-color="#dc69ff" stop-opacity=".75"/>
      <stop offset=".94" stop-color="#fff5ff"/><stop offset="1" stop-color="#984aff" stop-opacity="0"/>
    </radialGradient></defs>
    <ellipse cx="44" cy="62" rx="41" ry="52" fill="url(#ward)"/>
    <path fill="white" d="M17 20 L19 30 26 33 19 34 17 45 15 35 9 33 15 31
      M73 71 L75 79 82 81 75 82 73 92 71 83 65 81 71 79"/>""")
    draw("silenced", """
    <ellipse cx="44" cy="62" rx="30" ry="40" fill="#483a3a" opacity=".33"/>
    <path id="cross" d="M22 35 L65 84 M66 35 L23 84" stroke="#480709" stroke-width="7" opacity=".8"/>
    <path d="M20 33 L27 36 68 87 59 82 Z M68 33 L63 45 20 86 25 76 Z" fill="#ed222c" stroke="#ff6c48" stroke-width="1.5"/>""")
    draw("elusive", """
    <g fill="none" stroke="#27eacf" stroke-width="3" filter="url(#soft)">
      <ellipse cx="44" cy="62" rx="34" ry="45"/>
    </g>
    <g fill="#144f5f" stroke="#92ffec" stroke-width="1.6">
      <path d="M10 44 L15 59 10 74 5 59 Z M78 44 L83 59 78 74 73 59 Z"/>
      <path d="M13 43 Q22 17 44 17 Q66 17 75 43 Q60 11 32 22 Q20 27 13 43"/>
    </g>
    <path d="M10 54 L12 59 10 64 8 59 M78 54 L80 59 78 64 76 59" fill="white"/>""")
    draw("trigger", """
    <path d="M10 1 H18 L11 8 H16 L1 21 7 11 H2 Z" stroke="#3b2918" stroke-width="2.1" fill="#bf7c0e"/>
    <path d="M10 1 H18 L8 9 H14 L1 21 9 10 H3 Z" fill="#ffdb29"/>
    <path d="M10 1 H18 L11 3 3 10 Z M9 10 L14 9 1 21 Z" fill="#fff697"/>""", 19, 22)


if __name__ == "__main__":
    for premium in (False, True):
        dragon(premium)
        wind(premium)
    frost()
    wards()
