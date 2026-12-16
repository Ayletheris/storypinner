// the shared folder as a file explorer for the VR app, plus change tracking so both sides stay in sync
// - list a folder, send a file as it is (images for cards), write a text file, new folder, delete (to .trash, like Obsidian)
// - changes(since): what changed on disk since a version number. the folder is scanned again at most every 1.5 s,
//   only when someone asks (docker cant see windows file events, so polling is the reliable way)
const fs = require("node:fs");
const fsp = require("node:fs/promises");
const path = require("node:path");
const crypto = require("node:crypto");

const KINDS = { ".txt": "txt", ".md": "md", ".pdf": "pdf", ".png": "image", ".jpg": "image", ".jpeg": "image", ".canvas": "canvas" };
const MIME = { ".txt": "text/plain; charset=utf-8", ".md": "text/markdown; charset=utf-8", ".pdf": "application/pdf", ".png": "image/png", ".jpg": "image/jpeg", ".jpeg": "image/jpeg", ".canvas": "application/json; charset=utf-8", ".gif": "image/gif", ".webp": "image/webp" };
const { fail } = require("./fail");

// a file name Windows and Obsidian accept: no \ / : * ? " < > |, one space between words
const safeName = (s, fallback, max = 100) => String(s || fallback).trim().replace(/[\\/:*?"<>|]/g, "-").replace(/\s+/g, " ").slice(0, max) || fallback;

// write to a temp file next to it, then rename: a crash never leaves half a file
async function writeAtomic(full, data) {
  const tmp = full + "." + crypto.randomBytes(4).toString("hex") + ".tmp";
  await fsp.writeFile(tmp, data);
  await fsp.rename(tmp, full);
}
const kindOf = name => KINDS[path.extname(name).toLowerCase()] || "other";
const hidden = name => name.startsWith(".") || name === "node_modules";
const toId = rel => Buffer.from(rel).toString("base64url");

function createFiles({ dir }) {
  const root = path.resolve(dir);
  fs.mkdirSync(root, { recursive: true });

  // "a/b/c.md" -> full path; never outside the folder, never into hidden folders (.obsidian, .trash, .storypinner)
  function resolve(rel, { mustExist = true, allowRoot = false } = {}) {
    if (typeof rel !== "string" || rel.length > 1000 || rel.includes("\0")) fail("Bad path");
    const parts = rel.replace(/\\/g, "/").split("/").filter(Boolean);
    if (parts.some(p => p === ".." || p === "." || hidden(p))) fail("Bad path");
    if (!parts.length && !allowRoot) fail("Bad path");
    const full = path.join(root, ...parts);
    if (full !== root && !full.startsWith(root + path.sep)) fail("Bad path");
    if (mustExist && !fs.existsSync(full)) fail("Not found", 404);
    return { full, rel: parts.join("/") };
  }

  function entry(rel, st, name) {
    const folder = st.isDirectory();
    return { name, path: rel, type: folder ? "folder" : "file", kind: folder ? "folder" : kindOf(name), size: folder ? 0 : st.size, modified: Math.round(st.mtimeMs), ...(folder ? {} : { id: toId(rel) }) };
  }

  async function list(rel = "") {
    const { full, rel: r } = resolve(rel, { allowRoot: true });
    if (!(await fsp.stat(full)).isDirectory()) fail("Not a folder");
    const out = [];
    for (const e of await fsp.readdir(full, { withFileTypes: true })) {
      if (hidden(e.name) || (!e.isDirectory() && !e.isFile())) continue;
      const er = r ? r + "/" + e.name : e.name;
      try {
        const en = entry(er, await fsp.stat(path.join(full, e.name)), e.name);
        if (en.type === "folder") en.count = (await fsp.readdir(path.join(full, e.name))).filter(n => !hidden(n)).length;
        out.push(en);
      } catch {}
    }
    out.sort((a, b) => (a.type === b.type ? 0 : a.type === "folder" ? -1 : 1) || a.name.localeCompare(b.name, undefined, { numeric: true, sensitivity: "base" }));
    return { dir: r, parent: r ? (r.includes("/") ? r.slice(0, r.lastIndexOf("/")) : "") : null, entries: out };
  }

  async function info(rel) {
    const { full, rel: r } = resolve(rel);
    return entry(r, await fsp.stat(full), path.basename(full));
  }

  async function raw(rel) {
    const { full } = resolve(rel), st = await fsp.stat(full);
    if (!st.isFile()) fail("Not a file");
    return { full, size: st.size, mime: MIME[path.extname(full).toLowerCase()] || "application/octet-stream" };
  }

  // a name not taken yet: "Note.md", "Note 1.md", ...
  function free(rel) {
    const ext = path.extname(rel), base = rel.slice(0, rel.length - ext.length);
    for (let i = 0; i < 1000; i++) { const r = i ? `${base} ${i}${ext}` : rel; if (!fs.existsSync(resolve(r, { mustExist: false }).full)) return r; }
    fail("Too many files with that name");
  }

  // a picture from outside (Soft Shape) saved into the shared folder: dir/name.jpg, a free name
  async function writeImage(b = {}) {
    const bytes = b.bytes, ext = { "image/jpeg": ".jpg", "image/png": ".png", "image/webp": ".webp", "image/gif": ".gif" }[b.mime];
    if (!Buffer.isBuffer(bytes) || !bytes.length || bytes.length > 30 << 20) fail("Expected a picture");
    if (!ext) fail("Only jpg, png, webp and gif pictures");
    const name = safeName(b.name, "Picture", 80);
    const d = String(b.dir || "").replace(/^\/+|\/+$/g, "");
    const rel = free((d ? d + "/" : "") + name + ext);
    const { full, rel: r } = resolve(rel, { mustExist: false });
    await fsp.mkdir(path.dirname(full), { recursive: true });
    await writeAtomic(full, bytes);
    await scan(true);
    return info(r);
  }

  // new or changed text file. base = the date the app last saw; if the file changed on the pc since, 409
  async function writeText(b = {}) {
    if (typeof b.text !== "string" || b.text.length > 2_000_000) fail("Expected text");
    let rel = String(b.path || "");
    if (!rel) {
      const name = safeName(b.name, "Note");
      const d = String(b.dir || "").replace(/^\/+|\/+$/g, "");
      rel = free((d ? d + "/" : "") + (/\.(md|txt)$/i.test(name) ? name : name + ".md"));
    }
    const { full, rel: r } = resolve(rel, { mustExist: false });
    if (!/\.(md|txt|canvas)$/i.test(r)) fail("Only .md, .txt and .canvas files can be written");
    if (b.base != null && fs.existsSync(full) && Math.round((await fsp.stat(full)).mtimeMs) !== Number(b.base)) fail("The file changed on the pc. Open it again first.", 409);
    await fsp.mkdir(path.dirname(full), { recursive: true });
    await writeAtomic(full, b.text);
    await scan(true);
    return info(r);
  }

  async function mkdir(b = {}) {
    const d = String(b.dir || "").replace(/^\/+|\/+$/g, ""), name = safeName(b.name, "New folder");
    resolve(d, { allowRoot: true });
    const rel = free((d ? d + "/" : "") + name);
    await fsp.mkdir(resolve(rel, { mustExist: false }).full);
    await scan(true);
    return info(rel);
  }

  // like Obsidian: into the folder's own .trash, never really deleted
  async function trash(rel) {
    const { full, rel: r } = resolve(String(rel || ""));
    const tdir = path.join(root, ".trash");
    await fsp.mkdir(tdir, { recursive: true });
    let dest = path.join(tdir, path.basename(full));
    for (let i = 1; fs.existsSync(dest); i++) dest = path.join(tdir, path.basename(full).replace(/(\.\w+)?$/, ` ${i}$1`));
    await fsp.rename(full, dest);
    await scan(true);
    return { ok: true, path: r };
  }

  // ---------- change tracking ----------
  let snap = null, version = 1, log = [], lastScan = 0, scanning = null;
  async function walk() {
    const out = new Map(), stack = [""];
    while (stack.length) {
      const rel = stack.pop();
      let ents; try { ents = await fsp.readdir(path.join(root, rel), { withFileTypes: true }); } catch { continue; }
      for (const e of ents) {
        if (hidden(e.name)) continue;
        const r = rel ? rel + "/" + e.name : e.name;
        if (e.isDirectory()) { out.set(r + "/", "dir"); stack.push(r); }
        else if (e.isFile()) { try { const s = await fsp.stat(path.join(root, r)); out.set(r, s.size + ":" + Math.round(s.mtimeMs)); } catch {} }
      }
      if (out.size > 20000) break;
    }
    return out;
  }
  async function scan(force) {
    if (!force && Date.now() - lastScan < 1500) return;
    if (scanning) return scanning;
    scanning = (async () => {
      const now = await walk(), changed = [];
      if (snap) {
        for (const [p, s] of now) if (snap.get(p) !== s) changed.push({ path: p.replace(/\/$/, ""), change: snap.has(p) ? "changed" : "added", folder: p.endsWith("/") });
        for (const p of snap.keys()) if (!now.has(p)) changed.push({ path: p.replace(/\/$/, ""), change: "removed", folder: p.endsWith("/") });
      }
      snap = now; lastScan = Date.now();
      if (changed.length) { version++; for (const c of changed) log.push({ v: version, ...c }); if (log.length > 2000) log = log.slice(-1000); }
    })().finally(() => { scanning = null; });
    return scanning;
  }
  // since = the version the app has. reset = too old, reload everything
  async function changes(since) {
    await scan();
    since = Number(since) || 0;
    if (!since) return { version, changes: [] };
    if (log.length && since < log[0].v - 1) return { version, reset: true, changes: [] };
    const last = new Map();
    for (const c of log) if (c.v > since) last.set(c.path, c);
    return { version, changes: [...last.values()].map(({ v, ...c }) => c) };
  }

  // every file from the last scan, newest first: [{ path, name, kind, size, modified }]
  async function all(fresh = false) {
    await scan(fresh);
    const out = [];
    for (const [p, v] of snap || []) {
      if (p.endsWith("/")) continue;
      const [size, modified] = v.split(":").map(Number), name = p.slice(p.lastIndexOf("/") + 1);
      out.push({ path: p, name, kind: kindOf(name), size, modified, id: toId(p) });
    }
    return out.sort((a, b) => b.modified - a.modified);
  }

  return { root, resolve, list, info, raw, writeText, writeImage, mkdir, trash, changes, scan, toId, all };
}

module.exports = { createFiles, kindOf, writeAtomic };
