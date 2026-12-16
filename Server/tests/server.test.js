// node --test tests/   (temp library, fake model, no network)
const test = require("node:test");
const assert = require("node:assert");
const http = require("node:http");
const fs = require("node:fs");
const os = require("node:os");
const path = require("node:path");
const { execFileSync } = require("node:child_process");
const { createApp } = require("../server");

const hasPoppler = (() => { try { execFileSync("pdftotext", ["-v"], { stdio: "ignore" }); return true; } catch { return false; } })();

// smallest pdf: a page = a string (lines split on \n), outline = [{ title, page }] for its table of contents
function makePdf(pages, outline = []) {
  const objs = ["<< /Type /Catalog /Pages 2 0 R" + (outline.length ? ` /Outlines ${3 + pages.length * 2 + 1} 0 R` : "") + " >>", ""], kids = [];
  pages.forEach((t, i) => {
    const page = 3 + i * 2, content = page + 1;
    const s = "BT /F1 18 Tf 50 700 Td 22 TL " + t.split("\n").map(l => `(${l}) Tj T*`).join(" ") + " ET";
    kids.push(page + " 0 R");
    objs[page - 1] = `<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Contents ${content} 0 R /Resources << /Font << /F1 ${3 + pages.length * 2} 0 R >> >> >>`;
    objs[content - 1] = `<< /Length ${s.length} >>\nstream\n${s}\nendstream`;
  });
  objs[1] = `<< /Type /Pages /Kids [${kids.join(" ")}] /Count ${pages.length} >>`;
  objs.push("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>");
  if (outline.length) {
    const root = objs.length + 1, first = root + 1, last = root + outline.length;
    objs.push(`<< /Type /Outlines /First ${first} 0 R /Last ${last} 0 R /Count ${outline.length} >>`);
    outline.forEach((o, i) => objs.push(`<< /Title (${o.title}) /Parent ${root} 0 R` + (i ? ` /Prev ${first + i - 1} 0 R` : "") +
      (i < outline.length - 1 ? ` /Next ${first + i + 1} 0 R` : "") + ` /Dest [${3 + (o.page - 1) * 2} 0 R /XYZ 0 792 0] >>`));
  }
  let out = "%PDF-1.4\n"; const offs = [];
  objs.forEach((o, i) => { offs.push(out.length); out += `${i + 1} 0 obj\n${o}\nendobj\n`; });
  const xref = out.length;
  out += `xref\n0 ${objs.length + 1}\n0000000000 65535 f \n` + offs.map(o => String(o).padStart(10, "0") + " 00000 n \n").join("");
  return out + `trailer\n<< /Size ${objs.length + 1} /Root 1 0 R >>\nstartxref\n${xref}\n%%EOF\n`;
}

async function start(opts = {}) {
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), "sp-"));
  const lib = path.join(dir, "lib");
  fs.mkdirSync(path.join(lib, "sub"), { recursive: true });
  fs.writeFileSync(path.join(lib, "story.md"), "# One\n\nAna opens the door.\n\n# Two\n\nThe hall is empty.\n");
  fs.writeFileSync(path.join(lib, "sub", "plain.txt"), Array.from({ length: 12 }, (_, i) => `Paragraph ${i} ` + "word ".repeat(40)).join("\n\n"));
  fs.writeFileSync(path.join(lib, "skip.docx"), "x");
  if (hasPoppler) fs.writeFileSync(path.join(lib, "book.pdf"), makePdf(["First page here", "Second page here"]));
  const calls = [];
  const fake = async (url, init) => {
    if (url.includes("/api/storypinner/image/")) {
      calls.push({ url });
      if (url.includes("/image/404")) return new Response("{}", { status: 404 });
      return new Response(Buffer.from("89504e470d0a1a0a0000", "hex"), { status: 200, headers: { "Content-Type": "image/png" } });
    }
    const body = JSON.parse(init.body); calls.push({ url, body, auth: init.headers.Authorization });
    const n = Number(body.messages[0].content.match(/exactly (\d+)/)[1]);
    const content = opts.raw ?? JSON.stringify({ results: Array.from({ length: n }, (_, i) => ({ title: "T" + i, text: "Answer " + i })) });
    return new Response(JSON.stringify({ choices: [{ message: { content } }], usage: {} }), { status: 200 });
  };
  const app = createApp({ LIBRARY_DIR: lib, CACHE_DIR: path.join(dir, "cache"), AI_KEY: opts.noKey ? "" : "k", AI_BASE_URL: "https://example.test/v1", AI_MODEL: "m" }, { fetch: fake, log: () => {} });
  const server = http.createServer(app);
  await new Promise(r => server.listen(0, "127.0.0.1", r));
  const base = `http://127.0.0.1:${server.address().port}`;
  const req = async (p, body) => {
    const r = await fetch(base + p, body ? { method: "POST", body: JSON.stringify(body) } : {});
    const type = r.headers.get("content-type") || "";
    return { status: r.status, type, body: type.includes("json") ? await r.json() : Buffer.from(await r.arrayBuffer()) };
  };
  return { req, calls, lib, close: () => { server.close(); fs.rmSync(dir, { recursive: true, force: true }); } };
}

test("lists and reads documents, refuses paths outside", async () => {
  const s = await start();
  try {
    const { body } = await s.req("/api/docs");
    const names = body.docs.map(d => d.name).sort();
    assert.deepStrictEqual(names, hasPoppler ? ["book", "plain", "story"] : ["plain", "story"]);
    const plain = body.docs.find(d => d.name === "plain");
    assert.strictEqual(plain.folder, "sub");
    assert.strictEqual(plain.kind, "txt");
    const doc = (await s.req("/api/docs/" + plain.id)).body;
    assert.match(doc.text, /Paragraph 11/);
    const evil = Buffer.from("../../etc/passwd").toString("base64url");
    assert.strictEqual((await s.req("/api/docs/" + evil)).status, 404);
    assert.strictEqual((await s.req("/api/docs/" + Buffer.from("skip.docx").toString("base64url"))).status, 404);
    assert.strictEqual((await s.req("/api/health")).body.ai, true);
  } finally { s.close(); }
});

test("scenes: on headings, else by word count", async () => {
  const s = await start();
  try {
    const docs = (await s.req("/api/docs")).body.docs;
    const story = (await s.req(`/api/docs/${docs.find(d => d.name === "story").id}/scenes`)).body.scenes;
    assert.deepStrictEqual(story.map(x => x.title), ["One", "Two"]);
    assert.strictEqual(story[1].text, "The hall is empty.");
    const plain = (await s.req(`/api/docs/${docs.find(d => d.name === "plain").id}/scenes?words=100`)).body.scenes;
    assert.ok(plain.length >= 4 && plain.every(x => x.words >= 40));
  } finally { s.close(); }
});

test("pdf text, pages and page picture", { skip: !hasPoppler && "no poppler here" }, async () => {
  const s = await start();
  try {
    const pdf = (await s.req("/api/docs")).body.docs.find(d => d.name === "book");
    assert.strictEqual(pdf.pages, 2);
    assert.match((await s.req(`/api/docs/${pdf.id}?page=2`)).body.text, /Second page/);
    assert.deepStrictEqual((await s.req(`/api/docs/${pdf.id}/scenes`)).body.scenes.map(x => x.title), ["Page 1", "Page 2"]);
    const png = await s.req(`/api/docs/${pdf.id}/page/1.png?size=300`);
    assert.strictEqual(png.type, "image/png");
    assert.strictEqual(png.body.readUInt32BE(16) === 300 || png.body.readUInt32BE(20) === 300, true);
    assert.strictEqual((await s.req(`/api/docs/${pdf.id}/page/9.png`)).status, 404);
  } finally { s.close(); }
});

test("notes are new md files", async () => {
  const s = await start();
  try {
    const d = (await s.req("/api/notes", { title: "My idea!", text: "Hello there" })).body;
    assert.strictEqual(d.folder, "Notes");
    assert.match(d.text, /^# My idea!\n\nHello there/);
    assert.ok(fs.readdirSync(path.join(s.lib, "Notes"))[0].endsWith("-my-idea.md"));
  } finally { s.close(); }
});

test("ai actions: chain of docs, 3 paths, save as notes, custom needs a prompt", async () => {
  const s = await start();
  try {
    const menu = (await s.req("/api/actions")).body;
    assert.ok(menu.actions.some(a => a.id === "paths" && a.count === 3));
    const docs = (await s.req("/api/docs")).body.docs, ids = ["story", "plain"].map(n => docs.find(d => d.name === n).id);
    const r = (await s.req("/api/ai", { action: "paths", ids, save: true })).body;
    assert.strictEqual(r.results.length, 3);
    assert.ok(r.results.every(x => x.doc));
    const sent = s.calls[0].body.messages[1].content;
    assert.ok(sent.indexOf("Ana opens") < sent.indexOf("Paragraph 0"), "docs in the order picked");
    assert.strictEqual(s.calls[0].auth, "Bearer k");
    assert.strictEqual((await s.req("/api/ai", { action: "custom", ids })).status, 400);
    assert.strictEqual((await s.req("/api/ai", { action: "custom", ids, extra: "Rhyme it" })).body.results.length, 1);
    assert.strictEqual((await s.req("/api/ai", { action: "nope", ids })).status, 400);
  } finally { s.close(); }
});

test("model text that is not json becomes one card; no key = 503", async () => {
  let s = await start({ raw: "Just some prose." });
  try { assert.deepStrictEqual((await s.req("/api/ai", { action: "continue", text: "Once" })).body.results, [{ title: "", text: "Just some prose." }]); }
  finally { s.close(); }
  s = await start({ noKey: true });
  try { assert.strictEqual((await s.req("/api/ai", { action: "continue", text: "Once" })).status, 503); }
  finally { s.close(); }
});

test("book chapters: the pdf's table of contents, else chapter headings, else 10 pages; md headings", { skip: !hasPoppler && "no poppler here" }, async () => {
  const s = await start();
  try {
    const page = (title, n) => `${title}\nSome words on page ${n}.\nMore words here.`;
    const toc = Array.from({ length: 7 }, (_, i) => i === 0 ? "Cover" : i === 1 ? "Contents" : page(i % 2 ? "More text" : "Story", i + 1));
    fs.writeFileSync(path.join(s.lib, "toc.pdf"), makePdf(toc, [{ title: "The Lamp", page: 3 }, { title: "The Well", page: 5 }, { title: "The Door", page: 7 }]));
    const heads = ["Title page", page("Chapter 1\nThe Lamp", 2), page("x", 3), page("CHAPTER 2\nThe Well", 4), page("y", 5)];
    fs.writeFileSync(path.join(s.lib, "heads.pdf"), makePdf(heads));
    fs.writeFileSync(path.join(s.lib, "plainbook.pdf"), makePdf(Array.from({ length: 23 }, (_, i) => "Page text " + (i + 1))));
    const docs = (await s.req("/api/docs")).body.docs, id = n => docs.find(d => d.name === n).id;

    const a = (await s.req(`/api/docs/${id("toc")}/chapters`)).body;
    assert.strictEqual(a.from, "outline");
    assert.deepStrictEqual(a.chapters.map(c => [c.title, c.page, c.pages]), [["Start", 1, 2], ["The Lamp", 3, 2], ["The Well", 5, 2], ["The Door", 7, 1]]);
    const sc = (await s.req(`/api/docs/${id("toc")}/scenes`)).body.scenes;
    assert.deepStrictEqual(sc.map(x => x.title), ["Start", "The Lamp", "The Well", "The Door"]);
    assert.strictEqual(sc[1].page, 3);
    assert.match(sc[1].text, /page 3[\s\S]*page 4/);

    const b = (await s.req(`/api/docs/${id("heads")}/chapters`)).body;
    assert.strictEqual(b.from, "headings");
    assert.deepStrictEqual(b.chapters.map(c => [c.title, c.page]), [["Start", 1], ["Chapter 1: The Lamp", 2], ["CHAPTER 2: The Well", 4]]);

    const c = (await s.req(`/api/docs/${id("plainbook")}/chapters`)).body;
    assert.strictEqual(c.from, "pages");
    assert.deepStrictEqual(c.chapters.map(x => [x.title, x.pages]), [["Pages 1-10", 10], ["Pages 11-20", 10], ["Pages 21-23", 3]]);

    const m = (await s.req(`/api/docs/${id("story")}/chapters`)).body;
    assert.strictEqual(m.from, "text");
    assert.deepStrictEqual(m.chapters.map(x => x.title), ["One", "Two"]);
  } finally { s.close(); }
});

test("inspiration: picture descriptions from the model, words without a key, keep saves the picture", async () => {
  let s = await start();
  try {
    const docs = (await s.req("/api/docs")).body.docs, id = docs.find(d => d.name === "story").id;
    const q = (await s.req("/api/inspire", { ids: [id] })).body;
    assert.strictEqual(q.by, "ai");
    assert.strictEqual(q.queries.length, 3);
    assert.ok(s.calls[0].body.messages[0].content.includes("English description"));
    assert.ok(s.calls[0].body.messages[1].content.includes("Ana opens"));
    const k = (await s.req("/api/inspire/keep", { image: 12, title: "Usa / deal" })).body;
    assert.strictEqual(k.path, "Inspiration/Usa - deal 12.png");
    assert.ok(fs.existsSync(path.join(s.lib, "Inspiration", "Usa - deal 12.png")));
    assert.strictEqual((await s.req("/api/inspire/keep", { image: 12, title: "Usa / deal" })).body.path, "Inspiration/Usa - deal 12 1.png");
    assert.ok(s.calls.some(c => /:3456\/api\/storypinner\/image\/12\?size=1536$/.test(c.url)));
    assert.strictEqual((await s.req("/api/inspire/keep", { image: "x" })).status, 400);
    assert.strictEqual((await s.req("/api/inspire/keep", { image: 404 })).status, 502);
    assert.strictEqual((await s.req("/api/inspire", {})).status, 400);
  } finally { s.close(); }
  s = await start({ noKey: true });
  try {
    const q = (await s.req("/api/inspire", { text: "Felinarul albastru. Ilinca tine felinarul aprins pe deal, langa usa. Usa de pe deal." })).body;
    assert.strictEqual(q.by, "words");
    assert.ok(q.queries.some(x => x.text.includes("felinarul")));
    assert.ok(!q.queries.some(x => /ilinca/.test(x.text)), "names are left out");
  } finally { s.close(); }
});
