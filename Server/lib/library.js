// the document library: a folder with .txt / .md / .pdf files (subfolders too)
// - list, read the text (pdf through pdftotext, cached), render a pdf page as png (pdftoppm)
// - split a text into scenes (the "book as a chain")
// - chapters of a book: a pdf's own table of contents (outline, via pdftohtml), else pages that start
//   with "Chapter 3" / "Capitolul 3" / "III", else 10 pages at a time; a .md/.txt: its headings
// - new notes go into <library>/Notes as .md
const fs = require("node:fs");
const fsp = require("node:fs/promises");
const path = require("node:path");
const crypto = require("node:crypto");
const { execFile } = require("node:child_process");

const KINDS = { ".txt": "txt", ".md": "md", ".pdf": "pdf" };
const MAX_TEXT = 2_000_000; // chars kept from one document

const { fail } = require("./fail");
const run = (cmd, args, opts = {}) => new Promise((ok, no) =>
  execFile(cmd, args, { maxBuffer: 64 << 20, timeout: 60_000, ...opts }, (e, out) => e ? no(e) : ok(out)));

// id = path inside the library, base64url (so it fits in a url and never has slashes)
const toId = rel => Buffer.from(rel.split(path.sep).join("/")).toString("base64url");
const words = s => (s.match(/\S+/g) || []).length;

function createLibrary({ dir, cacheDir }) {
  fs.mkdirSync(dir, { recursive: true });
  fs.mkdirSync(cacheDir, { recursive: true });
  const root = path.resolve(dir);

  function resolve(id) {
    let rel;
    try { rel = Buffer.from(String(id), "base64url").toString("utf8"); } catch { fail("Not found", 404); }
    const full = path.resolve(root, rel);
    if (!full.startsWith(root + path.sep) || !KINDS[path.extname(full).toLowerCase()] || !fs.existsSync(full)) fail("Not found", 404);
    return full;
  }

  async function walk(d, out) {
    for (const e of await fsp.readdir(d, { withFileTypes: true })) {
      if (e.name.startsWith(".")) continue;
      const full = path.join(d, e.name);
      if (e.isDirectory()) await walk(full, out);
      else if (KINDS[path.extname(e.name).toLowerCase()]) out.push(full);
    }
    return out;
  }

  // cache key: path + size + date, so an edited file is read again
  async function cacheKey(full, extra = "") {
    const st = await fsp.stat(full);
    return crypto.createHash("sha256").update(full + "\0" + st.size + "\0" + st.mtimeMs + "\0" + extra).digest("hex").slice(0, 32);
  }

  // { text, pages: [text per page] } (pages only for pdf)
  async function read(full) {
    const kind = KINDS[path.extname(full).toLowerCase()];
    if (kind !== "pdf") {
      const text = (await fsp.readFile(full, "utf8")).replace(/^﻿/, "").replace(/\r\n?/g, "\n").slice(0, MAX_TEXT);
      return { text, pages: null };
    }
    const file = path.join(cacheDir, (await cacheKey(full)) + ".json");
    try { return JSON.parse(await fsp.readFile(file, "utf8")); } catch {}
    let raw;
    try { raw = await run("pdftotext", ["-enc", "UTF-8", full, "-"]); }
    catch { fail("Cannot read this pdf (is pdftotext installed?)", 415); }
    const pages = raw.replace(/\r\n?/g, "\n").split("\f").map(p => p.trim());
    if (pages.length > 1 && pages[pages.length - 1] === "") pages.pop();
    const out = { text: pages.join("\n\n").slice(0, MAX_TEXT), pages };
    await fsp.writeFile(file, JSON.stringify(out));
    return out;
  }

  function entry(full, r) {
    const rel = path.relative(root, full), st = fs.statSync(full);
    const preview = r.text.replace(/^#+\s*/gm, "").replace(/\s+/g, " ").trim().slice(0, 280);
    return {
      id: toId(rel), name: path.basename(full, path.extname(full)), path: rel.split(path.sep).join("/"),
      folder: path.dirname(rel) === "." ? "" : path.dirname(rel).split(path.sep).join("/"),
      kind: KINDS[path.extname(full).toLowerCase()], bytes: st.size, modified: Math.round(st.mtimeMs),
      pages: r.pages ? r.pages.length : 0, words: words(r.text), preview,
    };
  }

  async function list() {
    const files = await walk(root, []), docs = [];
    for (const f of files) {
      try { docs.push(entry(f, await read(f))); }
      catch (e) { docs.push({ ...entry(f, { text: "", pages: null }), error: e.message }); }
    }
    docs.sort((a, b) => b.modified - a.modified);
    return { docs };
  }

  async function get(id, q = {}) {
    const full = resolve(id), r = await read(full), d = entry(full, r);
    // page=n: only that page of a pdf
    if (q.page !== undefined && r.pages) {
      const n = Math.max(1, Math.min(r.pages.length, parseInt(q.page, 10) || 1));
      return { ...d, page: n, text: r.pages[n - 1] };
    }
    return { ...d, text: r.text };
  }

  // a pdf page as a png, longest side = size
  async function pageImage(id, n, size) {
    const full = resolve(id);
    if (KINDS[path.extname(full).toLowerCase()] !== "pdf") fail("Only pdf pages have pictures", 415);
    const r = await read(full);
    n = parseInt(n, 10);
    if (!(n >= 1 && n <= r.pages.length)) fail("No such page", 404);
    size = Math.max(256, Math.min(2048, parseInt(size, 10) || 1024));
    const base = path.join(cacheDir, (await cacheKey(full, n + "-" + size)));
    if (!fs.existsSync(base + ".png")) {
      try { await run("pdftoppm", ["-png", "-f", n, "-l", n, "-scale-to", size, "-singlefile", full, base]); }
      catch { fail("Cannot draw this page (is pdftoppm installed?)", 415); }
    }
    return base + ".png";
  }

  // the pdf's table of contents: [{ title, page }] at the top level that has more than one entry
  async function outline(full) {
    let xml;
    try { xml = await run("pdftohtml", ["-xml", "-stdout", "-i", "-q", "-f", "1", "-l", "1", full]); } catch { return []; }
    const levels = [];
    let depth = 0;
    for (const m of xml.matchAll(/<(\/?)outline>|<item(?:\s+page="(\d+)")?[^>]*>([\s\S]*?)<\/item>/g)) {
      if (m[0] === "<outline>") { depth++; continue; }
      if (m[0] === "</outline>") { depth--; continue; }
      const title = m[3].replace(/<[^>]+>/g, "").replace(/&amp;/g, "&").replace(/&lt;/g, "<").replace(/&gt;/g, ">").replace(/&quot;/g, '"').replace(/&#39;/g, "'").replace(/\s+/g, " ").trim();
      if (!m[2] || !title) continue;
      (levels[depth] ||= []).push({ title, page: Number(m[2]) });
    }
    return levels.find(l => l && l.length > 1) || [];
  }

  // pages that start a chapter: one of the first lines says so
  function headingPages(pages) {
    const word = /^(chapter|capitolul|capitol|chapitre|kapitel|part|partea|book|cartea)\s+[\w.-]+.{0,60}$/i, other = /^[IVXLC]{1,6}\.?$|^\d{1,2}\.?\s+\p{Lu}.{0,50}$/u;
    const isHead = l => word.test(l) || other.test(l);
    const out = [];
    pages.forEach((p, i) => {
      const lines = p.split("\n").map(l => l.trim()).filter(Boolean).slice(0, 3);
      const at = lines.findIndex(isHead);
      if (at < 0) return;
      let title = lines[at];
      if (title.length < 16 && lines[at + 1] && lines[at + 1].length < 60) title += ": " + lines[at + 1]; // "Chapter 3" + its name
      out.push({ title, page: i + 1 });
    });
    return out;
  }

  // chapters: { doc, name, from: "outline" | "headings" | "pages" | "text", chapters: [{ index, title, page?, pages?, words }] }
  async function chapters(id) {
    const full = resolve(id), r = await read(full), d = entry(full, r);
    if (!r.pages) {
      const sc = await scenes(id, { words: 2500 });
      return { doc: d.id, name: d.name, from: "text", chapters: sc.scenes.map(s => ({ index: s.index, title: s.title, words: s.words })) };
    }
    const file = path.join(cacheDir, (await cacheKey(full, "chapters")) + ".json");
    try { return JSON.parse(await fsp.readFile(file, "utf8")); } catch {}
    const n = r.pages.length, valid = l => l.filter(c => c.page >= 1 && c.page <= n).sort((a, b) => a.page - b.page)
      .filter((c, i, a) => i === 0 || c.page !== a[i - 1].page);
    let from = "outline", list = valid(await outline(full));
    if (list.length < 2) { from = "headings"; list = valid(headingPages(r.pages)); }
    if (list.length < 2) {
      from = "pages";
      list = [];
      for (let p = 1; p <= n; p += 10) list.push({ title: `Pages ${p}-${Math.min(n, p + 9)}`, page: p });
    }
    if (list[0].page > 1) list.unshift({ title: "Start", page: 1 }); // cover, contents, foreword
    const out = list.map((c, i) => {
      const end = i + 1 < list.length ? list[i + 1].page - 1 : n;
      return { index: i, title: c.title.slice(0, 120), page: c.page, pages: end - c.page + 1, words: words(r.pages.slice(c.page - 1, end).join(" ")) };
    });
    const result = { doc: d.id, name: d.name, from, chapters: out };
    await fsp.writeFile(file, JSON.stringify(result));
    return result;
  }

  // scenes: split on headings (#, Chapter / Capitolul / Part, ***, ---); a text with no headings
  // is cut into pieces of about `size` words on paragraph ends. pdf with no headings: one scene per page
  async function scenes(id, q = {}) {
    const full = resolve(id), r = await read(full), d = entry(full, r);
    const size = Math.max(80, Math.min(2000, parseInt(q.words, 10) || 350));
    const head = /^(#{1,6}\s+.+|(chapter|capitolul|capitol|part|partea|scene|scena)\b.{0,80}|\*\s*\*\s*\*|-{3,}|={3,})$/i;
    const lines = r.text.split("\n"), parts = [];
    let cur = { title: "", lines: [] };
    for (const line of lines) {
      if (head.test(line.trim())) {
        if (cur.lines.join("").trim()) parts.push(cur);
        const t = line.trim().replace(/^#+\s*/, "");
        cur = { title: /^[*\-=\s]+$/.test(t) ? "" : t, lines: [] };
      } else cur.lines.push(line);
    }
    if (cur.lines.join("").trim()) parts.push(cur);
    let out = [];
    const ch = r.pages && r.pages.length > 1 ? await chapters(id) : null;
    if (ch && ch.from !== "pages") out = ch.chapters.map(c => ({ title: c.title, page: c.page, text: r.pages.slice(c.page - 1, c.page - 1 + c.pages).join("\n\n").trim() }));
    else if (parts.length > 1) out = parts.map(p => ({ title: p.title, text: p.lines.join("\n").trim() }));
    else if (r.pages && r.pages.length > 1) out = r.pages.map((p, i) => ({ title: "Page " + (i + 1), page: i + 1, text: p }));
    else {
      let buf = [];
      for (const para of r.text.split(/\n\s*\n/)) {
        if (!para.trim()) continue;
        buf.push(para.trim());
        if (words(buf.join(" ")) >= size) { out.push({ title: "", text: buf.join("\n\n") }); buf = []; }
      }
      if (buf.length) out.push({ title: "", text: buf.join("\n\n") });
    }
    out = out.map((s, i) => ({ index: i, title: s.title || "Scene " + (i + 1), words: words(s.text), text: s.text, ...(s.page ? { page: s.page } : {}) }));
    return { doc: d.id, name: d.name, scenes: out };
  }

  // new note (or AI answer kept as a note): <library>/Notes/<name>.md
  async function addNote(b = {}) {
    const title = String(b.title || "").trim().slice(0, 120) || "Note";
    const text = String(b.text || "");
    if (text.length > 200_000) fail("Note too long");
    const folder = path.join(root, "Notes");
    await fsp.mkdir(folder, { recursive: true });
    const slug = title.toLowerCase().replace(/[^a-z0-9]+/g, "-").replace(/^-|-$/g, "").slice(0, 50) || "note";
    const stamp = new Date().toISOString().replace(/[-:]/g, "").replace(/\..*/, "").replace("T", "-");
    const full = path.join(folder, `${stamp}-${slug}.md`);
    await fsp.writeFile(full, `# ${title}\n\n${text.trim()}\n`, { flag: "wx" });
    return get(toId(path.relative(root, full)));
  }

  // the card info without the text (preview only)
  async function info(id) { const full = resolve(id); return entry(full, await read(full)); }

  // documents about some words (an image's tags, a card's title): name hits count more than text hits.
  // "long_hair" is searched as "long hair". returns the best ones with a short piece of text around the first hit
  async function search(terms, limit = 8) {
    const words = [...new Set((Array.isArray(terms) ? terms : String(terms || "").split(","))
      .map(t => String(t).toLowerCase().replace(/_/g, " ").replace(/\s+/g, " ").trim()).filter(t => t.length >= 3))].slice(0, 20);
    if (!words.length) return { results: [] };
    const out = [];
    for (const full of await walk(root, [])) {
      let r; try { r = await read(full); } catch { continue; }
      const name = path.basename(full, path.extname(full)).toLowerCase(), text = r.text.toLowerCase();
      let score = 0, first = -1;
      const hits = [];
      for (const w of words) {
        const inName = name.includes(w), at = text.indexOf(w);
        if (!inName && at < 0) continue;
        hits.push(w);
        score += (inName ? 5 : 0) + (at >= 0 ? 1 + Math.min(4, text.split(w).length - 2) * 0.5 : 0);
        if (at >= 0 && (first < 0 || at < first)) first = at;
      }
      if (!score) continue;
      const e = entry(full, r), from = Math.max(0, first - 60);
      out.push({ id: e.id, path: e.path, name: e.name, kind: e.kind, folder: e.folder, score, hits,
        snippet: first < 0 ? e.preview.slice(0, 140) : (from ? "..." : "") + r.text.slice(from, first + 100).replace(/\s+/g, " ").trim() + "..." });
    }
    out.sort((a, b) => b.score - a.score || a.name.localeCompare(b.name));
    return { results: out.slice(0, Math.max(1, Math.min(30, limit))) };
  }

  return { list, get, info, pageImage, scenes, chapters, addNote, search, readText: async id => (await read(resolve(id))).text };
}

module.exports = { createLibrary };
