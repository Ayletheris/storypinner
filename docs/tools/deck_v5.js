// storypinner deck v5: same sections as the course template, night look like the room,
// pictures as pinned photos, a section bar on top and a footer bar at the bottom.
// v5 adds "why vr" and "made by me / taken from", and says more about the graybox
const path = require("path");
const pptxgen = require("pptxgenjs");
const { applyTheme } = require(process.env.SKILL + "/scripts/apply_theme.js");

const SHOTS = "E:/CC/storypinner/docs/screenshots/";
const BOARD = "E:/CC/storypinner/docs/storyboard/";
const PICS = "E:/CC/storypinner/docs/slides_pics/";

const THEME = {
  name: "Storypinner Night",
  headFontFace: "Bahnschrift",
  bodyFontFace: "Segoe UI",
  colors: {
    dk1: "10162B", lt1: "E8ECF5", dk2: "0B1020", lt2: "FFFFFF",
    accent1: "7FE3FF", accent2: "E61433", accent3: "8FA0C0",
    accent4: "3D5A99", accent5: "C9D3E6", accent6: "1B2440",
    hlink: "7FE3FF", folHlink: "8FA0C0",
  },
};

const pres = new pptxgen();
pres.layout = "LAYOUT_WIDE"; // 13.33 x 7.5
pres.theme = { headFontFace: THEME.headFontFace, bodyFontFace: THEME.bodyFontFace };
pres.title = "Storypinner";
pres.author = "Aluculesei Robert Andrei";
const C = pres.SchemeColor;
const W = 13.333, M = 0.7;
const BAR = "0A0E1C", MUTED = "5A6888", SOFT = "D6E6F5";

// bottom bar on every content slide: who / what on the left, slide number on the right
pres.defineSlideMaster({
  title: "Night",
  background: { color: "10162B" },
  slideNumber: { x: W - 1.1, y: 7.1, w: 0.6, h: 0.4, fontSize: 11, color: "8FA0C0", align: "right", valign: "middle" },
  objects: [
    { rect: { x: 0, y: 7.1, w: W, h: 0.4, fill: { color: BAR } } },
    { text: { text: "storypinner   /   Aluculesei Robert Andrei   /   3A4   /   introduction to mixed realities", options: { x: M, y: 7.1, w: 9, h: 0.4, fontSize: 10, color: MUTED, valign: "middle", margin: 0 } } },
    { placeholder: { options: { name: "title", type: "title", x: M, y: 0.95, w: 12, h: 0.75, fontSize: 30, color: C.background1, align: "left", valign: "top", margin: 0 }, text: "" } },
  ],
});
pres.defineSlideMaster({
  title: "Cover",
  background: { color: "0B1020" },
  objects: [
    { rect: { x: 0, y: 0, w: W, h: 0.22, fill: { color: "7FE3FF" } } },
    { rect: { x: 0, y: 7.1, w: W, h: 0.4, fill: { color: BAR } } },
    { placeholder: { options: { name: "title", type: "title", x: M, y: 2.2, w: 6, h: 1.2, fontSize: 60, color: C.background1, align: "left", valign: "bottom", margin: 0 }, text: "" } },
  ],
});

let n = 0;
const id = (s) => `${s}-${++n}`;
const rad = (d) => (d * Math.PI) / 180;

// top bar: just a plain colored strip
function topBar(s) {
  s.addShape(pres.shapes.RECTANGLE, { x: 0, y: 0, w: W, h: 0.22, fill: { color: "7FE3FF" }, line: { type: "none" }, objectName: id("top-bar") });
}

// a pinned photo: white frame (thicker at the bottom), the picture (or a gray spot),
// a handwritten-ish caption under it, red pin on top. rot = degrees, a little crooked
function photo(s, cx, cy, w, h, rot, caption, img) {
  const th = rad(rot);
  const at = (dx, dy) => [cx + dx * Math.cos(th) - dy * Math.sin(th), cy + dx * Math.sin(th) + dy * Math.cos(th)];
  s.addShape(pres.shapes.RECTANGLE, {
    x: cx - w / 2, y: cy - h / 2, w, h, rotate: rot, fill: { color: "F4F1EA" }, line: { type: "none" },
    shadow: { type: "outer", color: "000000", opacity: 0.45, blur: 8, offset: 3, angle: 90 }, objectName: id("photo-frame"),
  });
  const pad = 0.13, bottom = 0.5;
  const iw = w - 2 * pad, ih = h - pad - bottom;
  const [ix, iy] = at(0, -h / 2 + pad + ih / 2);
  if (img)
    s.addImage({ path: img, x: ix - iw / 2, y: iy - ih / 2, w: iw, h: ih, rotate: rot, sizing: { type: "cover", w: iw, h: ih }, altText: caption, objectName: id("photo-img") });
  else
    s.addShape(pres.shapes.RECTANGLE, { x: ix - iw / 2, y: iy - ih / 2, w: iw, h: ih, rotate: rot, fill: { color: "BFC5D2" }, line: { type: "none" }, objectName: id("photo-spot") });
  const [tx, ty] = at(0, h / 2 - bottom / 2);
  s.addText(caption, { x: tx - iw / 2, y: ty - bottom / 2, w: iw, h: bottom, rotate: rot, fontFace: "Segoe Print", fontSize: 11, color: "4A4A55", align: "center", valign: "middle", margin: 0, isTextBox: true, objectName: id("photo-caption") });
  const [px, py] = at(0, -h / 2 + 0.06);
  s.addShape(pres.shapes.OVAL, { x: px - 0.11, y: py - 0.11, w: 0.22, h: 0.22, fill: { color: "E61433" }, line: { color: "8C0A1F", width: 1 }, objectName: id("pin") });
}

function slide(section, title, kicker) {
  const s = pres.addSlide({ masterName: "Night" });
  topBar(s);
  s.addText(title, { placeholder: "title" });
  s.addText(kicker, { x: M, y: 0.62, w: 6, h: 0.3, fontSize: 11, color: "7FE3FF", margin: 0, isTextBox: true, objectName: id("kicker") });
  return s;
}

// lines of text. an item can be "plain" or ["bold bit", " rest"]
function lines(s, items, x, y, w, h, size = 16) {
  const runs = [];
  items.forEach((it, i) => {
    const last = i === items.length - 1;
    if (Array.isArray(it)) {
      runs.push({ text: it[0], options: { bold: true, color: "7FE3FF" } });
      runs.push({ text: it[1], options: { color: SOFT, breakLine: !last } });
    } else runs.push({ text: it, options: { color: SOFT, breakLine: !last } });
  });
  s.addText(runs, { x, y, w, h, fontSize: size, valign: "top", margin: 0, paraSpaceAfter: 9, isTextBox: true, objectName: id("lines") });
}

const label = (s, text, x, y, w = 5) =>
  s.addText(text, { x, y, w, h: 0.38, fontSize: 15, bold: true, color: "7FE3FF", margin: 0, isTextBox: true, objectName: id("label") });

// ---------- 1. cover ----------
let s = pres.addSlide({ masterName: "Cover" });
s.addText("Storypinner", { placeholder: "title" });
s.addText("a room in vr where you pin your pictures with your hands, and slowly turn them into a story", { x: M, y: 3.55, w: 6, h: 0.9, fontSize: 18, color: "8FA0C0", margin: 0, isTextBox: true, objectName: "tagline" });
s.addText("Aluculesei Robert Andrei  /  3A4  /  introduction to mixed realities", { x: M, y: 7.1, w: 9, h: 0.4, fontSize: 11, color: MUTED, valign: "middle", margin: 0, isTextBox: true, objectName: "byline" });
photo(s, 9.0, 2.35, 3.8, 2.65, -4, "the room at night", PICS + "jpg/blender_north.jpg");
photo(s, 11.4, 4.75, 2.9, 2.4, 5, "cards around me", PICS + "jpg/frame1.jpg");
photo(s, 8.3, 5.5, 2.5, 2.2, 2, "graybox", PICS + "jpg/solid_start.jpg");

// ---------- 2. content ----------
s = slide(0, "Content", "what we go through");
lines(s, [
  ["01  ", "short description & team"], ["02  ", "what is it? / why vr"], ["03  ", "scope and logic"],
  ["04  ", "modelling environment (graybox)"], ["05  ", "modelling components"], ["06  ", "prototyping - implementation"],
  ["07  ", "made by me / taken from"], ["08  ", "prototyping - testing conclusions"], ["09  ", "next steps"], ["10  ", "relevant links"],
], M, 1.95, 6.5, 4.9, 17);
photo(s, 9.9, 4.1, 4.6, 3.0, 3, "me in storypinner (in my head)", PICS + "jpg/lab_meme.jpg");

// ---------- 3. short description + team ----------
s = slide(0, "Storypinner", "01 / short description & team");
label(s, "short description", M, 1.95);
lines(s, [
  "a room in vr where your pictures (from the pc and from pinterest) show up as cards.",
  "you grab them with your hands, pull them close, leave them floating around you and flick away what you dont want. it's like spreading printed photos on a desk, but the desk is the whole room.",
], M, 2.4, 6.6, 2.4);
label(s, "team", M, 4.85);
lines(s, [
  "Aluculesei Robert Andrei (individual project)",
  "meta quest 2, hand tracking only, no controllers",
], M, 5.3, 6.6, 1.3);
photo(s, 10.0, 4.0, 4.2, 4.2, -3, "in the headset (demo)", PICS + "jpg/frame3.jpg");

// ---------- 4. what is it ----------
s = slide(1, "Storypinner - What is it?", "02 / what is it");
lines(s, [
  ["a mind palace ", "is an old memory trick (the method of loci): you picture a place you know well and leave each thing you want to remember somewhere in it. walking through the place in your head brings them back."],
  ["storypinner makes that place real. ", "you dont imagine the room, you stand in it. an image left by the window is still by the window next week, so your memory works with the space, not with a list."],
  ["a place that is yours. ", "a corner you can change more than your own house: images anywhere, your own 3d models, your own decorations."],
  ["where stories come to life. ", "ideas tied together as branching paths, so you see where a story can go."],
  ["everything together. ", "your images (analysed locally on your pc), pinterest, notes and books, in one room."],
  ["today it is small: ", "one dark room, a window and a ring of cards. it is meant to grow into a place you call yours."],
], M, 1.9, 7.8, 5.1, 14);
photo(s, 10.4, 3.0, 3.3, 2.5, 4, "the ring of cards", PICS + "jpg/frame1.jpg");
photo(s, 11.3, 5.4, 2.6, 2.1, -5, "a card + save button", PICS + "jpg/frame2.jpg");

// ---------- 4b. why vr ----------
s = slide(1, "Storypinner - Why VR?", "02 / why vr");
lines(s, [
  ["space instead of a scroll. ", "on a screen you see 10 pins at a time and scroll forever. here 60 cards are around you at once and you turn your head to see them"],
  ["you remember where you put things. ", "a card left on your left stays on your left, also next time. a flat board has no \"where\""],
  ["only your hands. ", "grab, pull closer, make bigger with two hands, flick away. like printed photos on a desk, no mouse and no menus"],
  ["a quiet room. ", "dark room, one window, the moon. nothing else on the screen, so you look at the images and not at tabs"],
  ["why not ar: ", "your real room is messy and small, the cards need a calm dark place to stand out"],
], M, 1.95, 7.4, 4.9, 15);
photo(s, 10.4, 4.1, 3.8, 3.8, 3, "screen vs room", PICS + "jpg/screen_vs_room.jpg");

// ---------- 5. scope and logic ----------
s = slide(2, "Storypinner - Scope and Logic", "03 / scope and logic");
label(s, "scope", M, 1.95);
lines(s, [
  "a calm place to collect and arrange reference images for a story, using only your hands. the prototype covers the room, the cards, grabbing and pinterest boards.",
  ["changed since tema 5: ", "the shelf with drawers and the strings came after the cards. getting the hands right on the quest took first place, story threads and ai come next"],
], M, 2.4, 7.4, 1.5, 14);
label(s, "logic: the loop", M, 3.8);
lines(s, [
  ["nod", "  to load in, you end up in front of the window"],
  ["clap", "  the cards come out in a ring"],
  ["point + pinch", "  grab a card (pinch empty space to spin the ring)"],
  ["let go", "  it stays floating, tap it for details and save buttons"],
  ["flick", "  send it back to the stack (a fist right after brings it back)"],
], M, 4.25, 7.4, 2.8, 15);
photo(s, 10.4, 4.1, 3.6, 4.0, 2, "the loop", PICS + "jpg/loop.jpg");

// ---------- 6. modelling environment ----------
s = slide(3, "Storypinner - Modelling Environment", "04 / modelling environment (graybox)");
lines(s, [
  ["the room: ", "40 x 80 m, 14 m high, dark, with one 10 x 6 m window and the moon. light comes in as rays through the fog, so the cards stand out. you start on a rug 4 m from the window."],
  ["graybox: ", "everything is boxes, cylinders and spheres at real scale, made by a python script in blender (Blender/graybox.py). only a few props near you: desk, chair, shelf with files, a book, cards."],
  ["organised: ", "each prop is its own model with the pivot at its base. the script writes layout.json, unity places one prefab of each from it. one change in the script = same room in blender and unity."],
], M, 1.85, 11.9, 2.15, 13);
photo(s, 2.6, 5.15, 3.6, 2.6, -3, "blender: the whole room", PICS + "jpg/blender_over.jpg");
photo(s, 6.65, 5.05, 3.6, 2.6, 2, "blender: graybox, start spot", PICS + "jpg/solid_start.jpg");
photo(s, 10.7, 5.2, 3.6, 2.6, -1.5, "unity: moon through the window", PICS + "jpg/unity_north.jpg");

// ---------- 7. modelling components ----------
s = slide(4, "Storypinner - Modelling Components", "05 / modelling components");
lines(s, [
  ["card ring", " - the cards sit in a ring around you. you can spin it like a store pillar, going forward loads new images"],
  ["hand ray", " - starts at the index finger, a small dot shows what you point at"],
  ["bottom bar", " - two icons, local and pinterest, you press them with your finger"],
  ["boards strip", " - your pinterest boards as small buttons, plus my board / more like this"],
  ["card details", " - tap a floating card: info on the left, save locally / save to board on the right"],
], M, 1.95, 7.4, 4.9, 15);
photo(s, 10.5, 4.1, 3.8, 3.9, -4, "props near you (graybox)", PICS + "jpg/solid_desk.jpg");

// ---------- 8. implementation ----------
s = slide(5, "Storypinner - Prototyping: Implementation", "06 / implementation");
lines(s, [
  ["unity 6 (urp)", " with openxr and xr hands, same setup as the labs"],
  ["my own interaction code", " - pinch, flick, clap and grab are read from the finger joints, not from the toolkit rays (those felt laggy)"],
  ["my own server", " - soft shape, a node app on my pc. it gives the image library, live pinterest boards and pins, and saves"],
  ["runs over link", " or as an apk on the quest, the quest reaches my pc through tailscale"],
], M, 1.95, 7.4, 4.9, 15);
photo(s, 10.4, 4.0, 4.2, 3.5, 3, "running over link (demo)", PICS + "jpg/frame1.jpg");

// ---------- 8b. made by me / taken from ----------
s = slide(5, "Storypinner - Made by me / Taken from", "07 / made by me vs taken");
label(s, "made by me", M, 1.95);
lines(s, [
  ["the room", " - graybox script, layout, materials, moon, fog rays"],
  ["interaction", " - hand ray, pinch, flick, fist undo, clap, grab, two hand scale, ring spin"],
  ["ui", " - card ring, bottom bar, boards strip, card details"],
  ["quest fixes", " - head tracking backup, hand fixes, image loading"],
  ["server", " - soft shape (node): library, pinterest, saving"],
], M, 2.4, 6.0, 2.6, 13);
photo(s, 3.4, 5.8, 3.0, 2.05, -2, "my scripts", PICS + "jpg/code.jpg");
photo(s, 9.8, 5.8, 3.0, 2.05, 2, "unity samples + mine", PICS + "jpg/samples.jpg");
label(s, "taken from other sources", 7.0, 1.95);
lines(s, [
  ["unity", " - urp, openxr, xr hands"],
  ["xr interaction toolkit 3.6.1", " - xr rig (hands demo), device simulator (editor only)"],
  ["xr hands sample", " - the hand meshes"],
  ["lab setup", " - xr packages and settings from the labs"],
  ["images", " - my own library and pinterest (not mine, only shown)"],
], 7.0, 2.4, 5.6, 2.6, 13);

// ---------- 9. testing ----------
s = slide(6, "Storypinner - Prototyping: Testing Conclusions", "08 / testing conclusions");
lines(s, [
  ["the toolkit ray felt laggy", " -> my own ray, from the index finger, frozen while you pinch"],
  ["pinch fired too easily", " -> stricter distance, smoothed, fingers have to stay together a bit"],
  ["random flicks", " -> only in view, and only when the fingers snap open, not when the arm moves"],
  ["my hand cut holes in the ui", " -> the hand is drawn last"],
  ["the fog covered the cards", " -> fog is drawn before them (and off on the quest)"],
  ["apk stuck at nod", " -> i read the head pose myself"],
  ["no hands in the apk", " -> the device simulator removed them, now it's only in the editor"],
  ["blurry images on the quest", " -> mipmaps and bigger images"],
], M, 1.95, 7.6, 4.9, 14);
photo(s, 10.6, 4.1, 3.9, 3.0, 4, "link vs apk", PICS + "jpg/meme_apk.jpg");

// ---------- 10. next steps ----------
s = slide(7, "Storypinner - What are the next steps?", "09 / next steps");
lines(s, [
  ["story threads", " - tie text cards together with strings, pick what the ai should do"],
  ["3 story paths", " - the ai suggests three ways the story can go, as ghost cards"],
  ["tags", " - tap a tag on an image and see similar images and notes"],
  ["book as a chain", " - a long text split into scenes, already in order and linked"],
  ["testing", " - let other people try it and see where they get stuck"],
], M, 1.95, 7.4, 4.9, 15);
photo(s, 10.4, 4.1, 4.0, 3.6, -2, "storyboard: strings", PICS + "jpg/sb08.jpg");

// ---------- 11. links ----------
s = slide(8, "Storypinner - Relevant Links", "10 / links");
s.addText([
  { text: "github  ", options: { bold: true, color: "FFFFFF" } }, { text: "github.com/Ayletheris/storypinner", options: { hyperlink: { url: "https://github.com/Ayletheris/storypinner" }, color: "7FE3FF", breakLine: true } },
  { text: "state of the art  ", options: { bold: true, color: "FFFFFF" } }, { text: "google doc (tema 4)", options: { hyperlink: { url: "https://docs.google.com/document/d/1ISRN_SnLLyiOWoaZlD__LqiLcTXfk2tYprkik-1qxUc/edit?usp=sharing" }, color: "7FE3FF", breakLine: true } },
  { text: "main modules  ", options: { bold: true, color: "FFFFFF" } }, { text: "google doc (tema 5, story map + storyboard)", options: { hyperlink: { url: "https://docs.google.com/document/d/1Y4efqNdeUUfywyRKNcmhAzpjsgUnVZtKMHkzw0swKtA/edit?usp=sharing" }, color: "7FE3FF", breakLine: true } },
  { text: "demo video  ", options: { bold: true, color: "FFFFFF" } }, { text: "youtu.be/Ni51JhaWoIg", options: { hyperlink: { url: "https://youtu.be/Ni51JhaWoIg" }, color: "7FE3FF" } },
], { x: M, y: 2.0, w: 7.4, h: 3.0, fontSize: 17, valign: "top", margin: 0, paraSpaceAfter: 12, isTextBox: true, objectName: "links" });
s.addText("thanks!", { x: M, y: 5.6, w: 5, h: 0.8, fontSize: 32, fontFace: "Bahnschrift", color: "FFFFFF", margin: 0, isTextBox: true, objectName: "thanks" });
photo(s, 10.3, 4.0, 3.2, 3.6, 3, "demo video", PICS + "jpg/qr_demo.jpg");

(async () => {
  const out = process.argv[2] || "Storypinner_v4.pptx";
  await pres.writeFile({ fileName: out });
  await applyTheme(out, THEME);
  console.log("wrote " + out);
})();
