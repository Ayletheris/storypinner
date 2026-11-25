# fills the course template (IMR08_04 slides 1-12) with storypinner, drops everything else
import sys
from pptx import Presentation
from pptx.util import Inches, Pt
from pptx.dml.color import RGBColor
from pptx.enum.text import PP_ALIGN, MSO_ANCHOR
from pptx.oxml.ns import qn
from lxml import etree

src, out = sys.argv[1], sys.argv[2]
p = Presentation(src)

# keep template slides 1-4 and 6-12 (5 is the teacher's checklist, 13+ is the example project)
keep = [1, 2, 3, 4, 6, 7, 8, 9, 10, 11, 12]
ids = p.slides._sldIdLst
for i, sld in reversed(list(enumerate(list(ids), 1))):
    if i not in keep:
        p.part.drop_rel(sld.rId)
        ids.remove(sld)

S = list(p.slides)
NAME = "Storypinner"


def ph(slide, kind):
    for sh in slide.placeholders:
        if sh.placeholder_format.type is not None and kind in str(sh.placeholder_format.type):
            return sh
    raise KeyError(kind)


def set_title(slide, text):
    tf = ph(slide, "TITLE").text_frame
    # keep the first run's look, just swap the words
    para = tf.paragraphs[0]
    runs = para.runs
    runs[0].text = text
    for r in runs[1:]:
        r.text = ""
    for extra in tf.paragraphs[1:]:
        extra._p.getparent().remove(extra._p)


def set_body(slide, lines, width=None):
    """lines: list of str or ("b", str) for a bold heading line or ("", "") for an empty line"""
    box = ph(slide, "BODY")
    if width:
        box.width = Inches(width)
    tf = box.text_frame
    for extra in tf.paragraphs[1:]:
        extra._p.getparent().remove(extra._p)
    first = True
    for line in lines:
        bold = isinstance(line, tuple)
        text = line[1] if bold else line
        para = tf.paragraphs[0] if first else tf.add_paragraph()
        first = False
        for r in list(para.runs):
            r._r.getparent().remove(r._r)
        # same bullets for every line (the template's first line had its own no-bullet style)
        old = para._p.find(qn("a:pPr"))
        if old is not None:
            para._p.remove(old)
        if bold:
            # headings and empty lines: no bullet, no indent
            pPr = para._p.get_or_add_pPr()
            pPr.set("marL", "0")
            pPr.set("indent", "0")
            pPr.insert(0, etree.SubElement(pPr, qn("a:buNone")))
        r = para.add_run()
        r.text = text
        if bold and text:
            r.font.bold = True


def img(slide, x, y, w, h, hint):
    """plain gray box where a picture / meme / video goes"""
    sh = slide.shapes.add_shape(1, Inches(x), Inches(y), Inches(w), Inches(h))
    sh.fill.solid()
    sh.fill.fore_color.rgb = RGBColor(0xE6, 0xE6, 0xE6)
    sh.line.color.rgb = RGBColor(0xBF, 0xBF, 0xBF)
    sh.shadow.inherit = False
    tf = sh.text_frame
    tf.word_wrap = True
    tf.vertical_anchor = MSO_ANCHOR.MIDDLE
    para = tf.paragraphs[0]
    para.alignment = PP_ALIGN.CENTER
    r = para.add_run()
    r.text = "[ " + hint + " ]"
    r.font.size = Pt(11)
    r.font.color.rgb = RGBColor(0x80, 0x80, 0x80)
    sh.name = "pic slot"


# 1. title
s = S[0]
set_title(s, NAME)
sub = ph(s, "SUBTITLE").text_frame
sub.paragraphs[0].runs[0].text = "Aluculesei Robert Andrei | 3A4"
for r in sub.paragraphs[0].runs[1:]:
    r.text = ""

# 2. content (keeps the "CONTENT" picture from the template)
s = S[1]
set_body(s, ["Short description & team", "What is it?", "Scope and logic", "Modelling environment",
             "Modelling components", "Functional prototyping - implementation",
             "Functional prototyping - testing conclusions", "Next steps", "Relevant links"])

# 3. short description + team
s = S[2]
set_title(s, NAME)
set_body(s, [("b", "Short description"),
             "a room in VR where your pictures (from the pc and from pinterest) show up as cards. you grab them with your hands, pull them close, leave them floating, flick away what you dont want",
             ("", ""), ("b", "Team"),
             "Aluculesei Robert Andrei (individual project)"], width=5.2)
img(s, 5.9, 1.45, 3.7, 3.4, "poza cu mine in casca / meme")

# 4. what is it
s = S[3]
set_title(s, NAME + " - What is it?")
set_body(s, ["basically a moodboard you can walk around in",
             "clap and your images come out around you",
             "pinch to grab one, 2 hands to make it bigger",
             "what you leave floating stays there",
             "local images + your pinterest boards",
             "quest 2, hands only"], width=5.2)
img(s, 5.9, 1.45, 3.7, 3.4, "screenshot: ring of cards")

# 6. scope and logic
s = S[4]
set_title(s, NAME + " - Scope and Logic")
set_body(s, [("b", "Scope:"),
             "a calm place to collect and arrange reference images for a story, only with your hands",
             ("", ""), ("b", "Logic:"),
             "nod -> clap -> pinch to grab -> let go, it floats -> tap for details -> flick it back",
             "pinch on empty space spins the ring"], width=5.6)
img(s, 6.2, 1.45, 3.4, 3.4, "schita / diagrama cu loop-ul")

# 7. modelling environment
s = S[5]
set_title(s, NAME + " - Modelling Environment")
set_body(s, ["big dark room at night, one huge window with the moon",
             "moonlight comes in as rays through fog",
             "desk with a lamp, shelf with files, curtains, a rug, fairy lights",
             "graybox made from boxes in blender (python script), then unity"], width=9.3)
img(s, 0.4, 3.15, 2.95, 1.85, "storyboard")
img(s, 3.5, 3.15, 2.95, 1.85, "graybox blender")
img(s, 6.6, 3.15, 2.95, 1.85, "unity, razele lunii")

# 8. modelling components
s = S[6]
set_title(s, NAME + " - Modelling Components")
set_body(s, ["card ring - cards around you, spins like a store pillar",
             "hand ray - starts at the index finger, dot shows what you point at",
             "bottom bar - switch between local / pinterest",
             "boards strip - your pinterest boards + My board / More like this",
             "card details - info on the left, Save locally / Save to board"], width=5.4)
img(s, 6.0, 1.45, 3.6, 3.4, "gif cu grab + flick")

# 9. implementation
s = S[7]
set_title(s, NAME + " - Functional Prototyping - Implementation")
set_body(s, ["unity 6 (URP), openxr + xr hands",
             "pinch / flick / clap / grab done by me from the finger joints",
             "images come from my own server (soft shape, node), incl. live pinterest",
             "runs over link, or as an apk on the quest (tailscale to reach my pc)"], width=5.4)
img(s, 6.0, 1.45, 3.6, 3.4, "video din casca")

# 10. testing
s = S[8]
set_title(s, NAME + " - Functional Prototyping - Testing Conclusions")
set_body(s, ["the toolkit ray was laggy -> wrote my own ray",
             "pinch triggered too easily -> stricter + hold a bit",
             "accidental flicks near my face / at the edges -> only when the hand is in view",
             "my hand cut holes in the buttons -> hand drawn last",
             "the fog was drawn over the cards -> fog drawn before them"], width=6.2)
img(s, 6.8, 1.45, 2.8, 3.4, "meme")

# 11. next steps
s = S[9]
set_title(s, NAME + " - What are the next steps?")
set_body(s, ["strings between text cards + AI that continues the story (3 paths)",
             "tags: tap one and see similar images",
             "a long text split into scenes, as a chain of cards",
             "test it with other people"], width=5.6)
img(s, 6.2, 1.45, 3.4, 3.4, "schita cu firele")

# 12. links
s = S[10]
set_title(s, NAME + " - Relevant Links")
set_body(s, ["github: github.com/Ayletheris/storypinner",
             "state of the art (tema 4): google doc",
             "main modules (tema 5): google doc",
             "demo video: ..."], width=6.0)
links = {0: "https://github.com/Ayletheris/storypinner",
         1: "https://docs.google.com/document/d/1ISRN_SnLLyiOWoaZlD__LqiLcTXfk2tYprkik-1qxUc/edit?usp=sharing",
         2: "https://docs.google.com/document/d/1Y4efqNdeUUfywyRKNcmhAzpjsgUnVZtKMHkzw0swKtA/edit?usp=sharing"}
for i, para in enumerate(ph(s, "BODY").text_frame.paragraphs):
    if i in links:
        para.runs[0].hyperlink.address = links[i]
img(s, 6.8, 1.45, 2.8, 2.8, "qr")

p.save(out)
print("saved", out, len(p.slides), "slides")
