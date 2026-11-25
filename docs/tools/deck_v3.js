// storypinner deck v3: same sections as the course template, own look:
// dark like the night room, pictures as pinned photos, a bit crooked on purpose
const pptxgen = require("pptxgenjs");
const { applyTheme } = require(process.env.SKILL + "/scripts/apply_theme.js");

const THEME = {
  name: "Storypinner Night",
  headFontFace: "Bahnschrift",
  bodyFontFace: "Segoe UI",
  colors: {
    dk1: "10162B", lt1: "E8ECF5", dk2: "0B1020", lt2: "FFFFFF",
    accent1: "F2B84B", accent2: "E61433", accent3: "8FA0C0",
    accent4: "3D5A99", accent5: "C9D3E6", accent6: "1B2440",
    hlink: "F2B84B", folHlink: "8FA0C0",
  },
};

const pres = new pptxgen();
pres.layout = "LAYOUT_WIDE"; // 13.33 x 7.5
pres.theme = { headFontFace: THEME.headFontFace, bodyFontFace: THEME.bodyFontFace };
pres.title = "Storypinner";
pres.author = "Aluculesei Robert Andrei";
const C = pres.SchemeColor;
const M = 0.7;

pres.defineSlideMaster({
  title: "Night",
  background: { color: "10162B" },
  slideNumber: { x: 12.4, y: 6.95, w: 0.5, h: 0.3, fontSize: 10, color: "5A6888", align: "right" },
  objects: [
    { placeholder: { options: { name: "title", type: "title", x: M, y: 0.55, w: 12, h: 0.9, fontSize: 30, color: C.background1, align: "left", valign: "top", margin: 0 }, text: "" } },
  ],
});
pres.defineSlideMaster({
  title: "Cover",
  background: { color: "0B1020" },
  objects: [
    { placeholder: { options: { name: "title", type: "title", x: M, y: 2.3, w: 6, h: 1.2, fontSize: 60, color: C.background1, align: "left", valign: "bottom", margin: 0 }, text: "" } },
  ],
});

let n = 0;
const id = (s) => `${s}-${++n}`;
const rad = (d) => (d * Math.PI) / 180;

// a pinned photo: white frame (thicker at the bottom), gray spot for the picture,
// handwritten-ish caption under it, red pin on top. rot = degrees, a little crooked
function photo(s, cx, cy, w, h, rot, hint) {
  const th = rad(rot);
  // move a point given in the photo's own frame (dx right, dy down) to the slide
  const at = (dx, dy) => [cx + dx * Math.cos(th) - dy * Math.sin(th), cy + dx * Math.sin(th) + dy * Math.cos(th)];
  s.addShape(pres.shapes.RECTANGLE, {
    x: cx - w / 2, y: cy - h / 2, w, h, rotate: rot, fill: { color: "F4F1EA" }, line: { type: "none" },
    shadow: { type: "outer", color: "000000", opacity: 0.45, blur: 8, offset: 3, angle: 90 }, objectName: id("photo-frame"),
  });
  const pad = 0.14, bottom = 0.55;
  const iw = w - 2 * pad, ih = h - pad - bottom;
  const [ix, iy] = at(0, -h / 2 + pad + ih / 2);
  s.addShape(pres.shapes.RECTANGLE, { x: ix - iw / 2, y: iy - ih / 2, w: iw, h: ih, rotate: rot, fill: { color: "BFC5D2" }, line: { type: "none" }, objectName: id("photo-spot") });
  const [tx, ty] = at(0, h / 2 - bottom / 2);
  s.addText(hint, { x: tx - iw / 2, y: ty - bottom / 2, w: iw, h: bottom, rotate: rot, fontFace: "Segoe Print", fontSize: 11, color: "4A4A55", align: "center", valign: "middle", margin: 0, isTextBox: true, objectName: id("photo-caption") });
  const [px, py] = at(0, -h / 2 + 0.06);
  s.addShape(pres.shapes.OVAL, { x: px - 0.11, y: py - 0.11, w: 0.22, h: 0.22, fill: { color: "E61433" }, line: { color: "8C0A1F", width: 1 }, objectName: id("pin") });
}

function slide(title, kicker) {
  const s = pres.addSlide({ masterName: "Night" });
  s.addText(title, { placeholder: "title" });
  if (kicker) s.addText(kicker, { x: M, y: 0.25, w: 6, h: 0.3, fontSize: 11, color: C.accent1, margin: 0, isTextBox: true, objectName: id("kicker") });
  return s;
}

// plain lines, first word bits can be bold with [b, rest]
function lines(s, items, x, y, w, h, size = 17) {
  const runs = [];
  items.forEach((it, i) => {
    const last = i === items.length - 1;
    if (Array.isArray(it)) {
      runs.push({ text: it[0], options: { bold: true, color: C.background1 } });
      runs.push({ text: it[1], options: { color: "C9D3E6", breakLine: !last } });
    } else runs.push({ text: it, options: { color: "C9D3E6", breakLine: !last } });
  });
  s.addText(runs, { x, y, w, h, fontSize: size, valign: "top", margin: 0, paraSpaceAfter: 10, isTextBox: true, objectName: id("lines") });
}

const label = (s, text, x, y, w = 5) =>
  s.addText(text, { x, y, w, h: 0.4, fontSize: 15, bold: true, color: C.accent1, margin: 0, isTextBox: true, objectName: id("label") });

// 1. cover
let s = pres.addSlide({ masterName: "Cover" });
s.addText("Storypinner", { placeholder: "title" });
s.addText("a room in vr where you pin your pictures with your hands", { x: M, y: 3.6, w: 6, h: 0.6, fontSize: 18, color: "8FA0C0", margin: 0, isTextBox: true, objectName: "tagline" });
s.addText("Aluculesei Robert Andrei  /  3A4", { x: M, y: 6.6, w: 6, h: 0.35, fontSize: 13, color: "5A6888", margin: 0, isTextBox: true, objectName: "byline" });
photo(s, 9.0, 2.2, 3.6, 3.1, -4, "the room at night");
photo(s, 11.4, 4.6, 2.7, 2.5, 5, "cards around me");
photo(s, 8.3, 5.6, 2.4, 2.2, 2, "meme");

// 2. content
s = slide("Content");
lines(s, [
  ["01  ", "short description & team"], ["02  ", "what is it?"], ["03  ", "scope and logic"],
  ["04  ", "modelling environment"], ["05  ", "modelling components"], ["06  ", "prototype - implementation"],
  ["07  ", "prototype - testing conclusions"], ["08  ", "next steps"], ["09  ", "relevant links"],
], M, 1.7, 6.5, 5.2, 18);
photo(s, 9.9, 4.0, 4.0, 3.9, 3, "meme: 400 saved pins, 0 used");

// 3. short description + team
s = slide("Storypinner", "01 / short description & team");
label(s, "short description", M, 1.75);
lines(s, ["a room in vr where your pictures (from the pc and from pinterest) show up as cards. you grab them with your hands, pull them close, leave them floating and flick away what you dont want."], M, 2.2, 6.4, 2.0);
label(s, "team", M, 4.35);
lines(s, ["Aluculesei Robert Andrei (individual project)", "meta quest 2, hands only, no controllers"], M, 4.8, 6.4, 1.4);
photo(s, 10.0, 3.9, 4.2, 4.2, -3, "me in the headset");

// 4. what is it
s = slide("Storypinner - What is it?", "02 / what is it");
lines(s, [
  "basically a moodboard you can walk around in",
  "clap and your images come out in a ring around you",
  "pinch to grab one, pull it closer, two hands to make it bigger",
  "what you leave floating is still there next time",
  "works with local images and with your pinterest boards",
], M, 1.8, 6.6, 4.5);
photo(s, 9.4, 3.0, 3.4, 2.8, 4, "the ring of cards");
photo(s, 10.9, 5.5, 2.9, 2.3, -5, "holding a card");

// 5. scope and logic
s = slide("Storypinner - Scope and Logic", "03 / scope and logic");
label(s, "scope", M, 1.75);
lines(s, ["a calm place to collect and arrange reference images for a story, using only your hands"], M, 2.2, 7.2, 1.0);
label(s, "logic", M, 3.4);
lines(s, [
  ["nod", "  to load in"], ["clap", "  cards come out"], ["point + pinch", "  grab a card"],
  ["let go", "  it stays floating"], ["tap", "  see details, save it"], ["flick", "  send it back"],
], M, 3.85, 7.0, 3.2, 16);
photo(s, 10.3, 4.0, 3.6, 4.1, 2, "sketch of the loop");

// 6. modelling environment
s = slide("Storypinner - Modelling Environment", "04 / modelling environment");
lines(s, [
  "big dark room at night, one huge window with the moon, light coming in through fog",
  "only a few things near you: desk + lamp, shelf with files, curtains, rug, fairy lights",
], M, 1.7, 11.8, 1.3, 16);
photo(s, 2.6, 4.9, 3.5, 3.0, -3, "storyboard");
photo(s, 6.6, 4.8, 3.5, 3.0, 2, "graybox in blender");
photo(s, 10.6, 4.95, 3.5, 3.0, -1.5, "unity, moon rays");

// 7. modelling components
s = slide("Storypinner - Modelling Components", "05 / modelling components");
lines(s, [
  ["card ring", " - cards around you, spins like a store pillar"],
  ["hand ray", " - starts at the index finger, a dot shows what you point at"],
  ["bottom bar", " - switch between local and pinterest"],
  ["boards strip", " - your pinterest boards + my board / more like this"],
  ["card details", " - info on the left, save buttons on the right"],
], M, 1.8, 7.2, 4.8, 16);
photo(s, 10.4, 3.9, 3.8, 3.9, -4, "gif: grab + flick");

// 8. implementation
s = slide("Storypinner - Prototyping: Implementation", "06 / implementation");
lines(s, [
  ["unity 6", " (urp), openxr + xr hands"],
  ["my own code", " for pinch / flick / clap / grab, from the finger joints"],
  ["my own server", " (soft shape, node) gives the images, incl. live pinterest"],
  ["runs", " over link or as an apk on the quest, tailscale to reach my pc"],
], M, 1.8, 7.0, 4.5, 16);
photo(s, 10.3, 3.9, 4.2, 3.6, 3, "video from the headset");

// 9. testing
s = slide("Storypinner - Prototyping: Testing Conclusions", "07 / testing conclusions");
lines(s, [
  ["laggy ray", " -> wrote my own"],
  ["pinch fired too easily", " -> stricter, hold it a bit"],
  ["random flicks near my face", " -> only when the hand is in view"],
  ["hand cut holes in the ui", " -> hand drawn last"],
  ["fog over the cards", " -> fog drawn before them"],
  ["apk stuck at nod", " -> read the head pose myself"],
], M, 1.8, 7.4, 4.9, 16);
photo(s, 10.5, 4.0, 3.6, 3.6, 4, "meme");

// 10. next steps
s = slide("Storypinner - What are the next steps?", "08 / next steps");
lines(s, [
  "strings between text cards + ai that continues the story (3 paths)",
  "tags: tap one and see similar images",
  "a long text split into scenes, as a chain of cards",
  "test it with other people",
], M, 1.8, 7.0, 4.0, 17);
photo(s, 10.2, 4.0, 4.0, 3.6, -2, "sketch: strings between cards");

// 11. links
s = slide("Storypinner - Relevant Links", "09 / links");
const link = (t, url) => ({ text: t, options: { hyperlink: { url }, color: C.accent1 } });
s.addText([
  { text: "github  ", options: { bold: true, color: C.background1 } }, { ...link("github.com/Ayletheris/storypinner", "https://github.com/Ayletheris/storypinner"), options: { ...link("", "https://github.com/Ayletheris/storypinner").options, breakLine: true } },
  { text: "state of the art  ", options: { bold: true, color: C.background1 } }, { text: "google doc (tema 4)", options: { hyperlink: { url: "https://docs.google.com/document/d/1ISRN_SnLLyiOWoaZlD__LqiLcTXfk2tYprkik-1qxUc/edit?usp=sharing" }, color: C.accent1, breakLine: true } },
  { text: "main modules  ", options: { bold: true, color: C.background1 } }, { text: "google doc (tema 5)", options: { hyperlink: { url: "https://docs.google.com/document/d/1Y4efqNdeUUfywyRKNcmhAzpjsgUnVZtKMHkzw0swKtA/edit?usp=sharing" }, color: C.accent1, breakLine: true } },
  { text: "demo video  ", options: { bold: true, color: C.background1 } }, { text: "...", options: { color: "8FA0C0" } },
], { x: M, y: 1.9, w: 7.2, h: 3.0, fontSize: 17, valign: "top", margin: 0, paraSpaceAfter: 12, isTextBox: true, objectName: "links" });
s.addText("thanks!", { x: M, y: 5.6, w: 5, h: 0.8, fontSize: 30, fontFace: "Bahnschrift", color: C.background1, margin: 0, isTextBox: true, objectName: "thanks" });
photo(s, 10.3, 3.8, 3.2, 3.6, 3, "qr code");

(async () => {
  const out = process.argv[2] || "Storypinner_v3.pptx";
  await pres.writeFile({ fileName: out });
  await applyTheme(out, THEME);
  console.log("wrote " + out);
})();
