// Storypinner server: documents + AI for the VR room
// GET  /api/health                     -> { ok, docs, ai, model }
// GET  /api/docs                       -> { docs: [{ id, name, kind, pages, words, preview, ... }] }
// GET  /api/docs/<id>?page=n           -> the document with its text (or one pdf page)
// GET  /api/docs/<id>/scenes?words=350 -> { scenes: [{ index, title, words, text }] }
// GET  /api/docs/<id>/chapters        -> { from, chapters: [{ index, title, page, pages, words }] } (the book reader)
// GET  /api/docs/<id>/page/<n>.png?size=1024 -> a pdf page as a picture
// POST /api/notes { title, text }      -> new note in the library, as a document
// GET  /api/actions                    -> what the dropdown shows
// POST /api/ai { action, ids: [...], text?, extra?, save? } -> { results: [{ title, text, doc? }] }
// the file explorer (wrist menu in VR):
// POST /api/inspire { ids?, text? }  -> { by: ai|words, queries: [{ title, text }] } picture descriptions for the image search
// POST /api/inspire/keep { image, title } -> a Soft Shape picture saved as Inspiration/<title> <id>.jpg, { path, ... }
// GET  /api/files?dir=a/b              -> { dir, parent, entries: [{ name, path, type, kind, size, modified, id? }] }
// GET  /api/files/raw?path=a/b.png     -> the file as it is
// POST /api/files/text { path? | dir + name, text, base? } -> new or changed .md/.txt (base = date seen, 409 if it changed)
// POST /api/files/folder { dir, name } / POST /api/files/trash { path }
// GET  /api/files/recent?limit=12      -> { files: [{ path, name, kind, size, modified }] } newest first
// GET  /api/files/search?q=a,b,c       -> { results: [{ path, name, kind, score, hits, snippet }], images: [...] }
//                                         documents about these words (an image's tags), and pictures named like them
// sync: GET /api/sync?since=<version>  -> { version, changes: [{ path, change, folder }], reset?, room: <rev> }
// the room: GET /api/room, PUT /api/room { base, center?, front?, cards, chain } (409 + { room } if it changed meanwhile)
const http = require("node:http");
const fs = require("node:fs");
const path = require("node:path");
const { createLibrary } = require("./lib/library");
const { createAi } = require("./lib/ai");
const { createFiles } = require("./lib/files");
const { createRoom } = require("./lib/room");
const { createInspire } = require("./lib/inspire");

function createApp(env = process.env, deps = {}) {
  const dir = env.LIBRARY_DIR || path.join(__dirname, "library");
  const library = createLibrary({ dir, cacheDir: env.CACHE_DIR || path.join(__dirname, ".cache") });
  const log = deps.log || (s => console.log(new Date().toISOString().slice(11, 19), s));
  const files = createFiles({ dir });
  const room = createRoom({ dir, files, log });
  files.scan(true).catch(() => {});

  // room cards with what the app shows on them (name, size, preview); a file that is gone is marked
  async function roomOut(r) {
    const cards = await Promise.all(r.cards.map(async c => {
      const out = { ...c };
      if (c.path) {
        try {
          const f = await files.info(c.path);
          out.file = { kind: f.kind, size: f.size, modified: f.modified };
          if (["txt", "md", "pdf"].includes(f.kind)) out.doc = await library.info(f.id);
        } catch { out.missing = true; }
      }
      return out;
    }));
    return { ...r, cards };
  }

  // the picked documents in order (at most 20) and the text the app sent, as one piece of text
  async function gather(b, between) {
    const ids = Array.isArray(b.ids) ? b.ids.slice(0, 20) : [];
    const parts = await Promise.all(ids.map(id => library.readText(String(id))));
    if (b.text) parts.push(String(b.text));
    return parts.join(between);
  }
  const ai = createAi({
    baseUrl: env.AI_BASE_URL || "https://api.deepseek.com/v1", key: env.AI_KEY || "", model: env.AI_MODEL || "deepseek-chat",
    promptsFile: env.PROMPTS_FILE || path.join(__dirname, "prompts.json"), fetchImpl: deps.fetch, log,
  });

  const inspire = createInspire({ ai, files, softShape: env.SOFT_SHAPE_URL ?? "http://host.docker.internal:3456", fetchImpl: deps.fetch });

  const send = (res, status, obj) => {
    const body = JSON.stringify(obj);
    res.writeHead(status, { "Content-Type": "application/json; charset=utf-8", "Content-Length": Buffer.byteLength(body), "Cache-Control": "no-store" });
    res.end(body);
  };

  function readBody(req) {
    return new Promise((ok, no) => {
      let size = 0; const chunks = [];
      req.on("data", c => { size += c.length; if (size > 1 << 20) { no(Object.assign(new Error("Too big"), { status: 413 })); req.destroy(); } else chunks.push(c); });
      req.on("end", () => { try { ok(chunks.length ? JSON.parse(Buffer.concat(chunks).toString("utf8")) : {}); } catch { no(Object.assign(new Error("Bad JSON"), { status: 400 })); } });
      req.on("error", no);
    });
  }

  async function route(req, res) {
    const url = new URL(req.url, "http://x"), q = Object.fromEntries(url.searchParams), p = url.pathname.replace(/\/+$/, "");
    const get = req.method === "GET", post = req.method === "POST";
    let m;
    if (get && p === "/api/health") {
      const { docs } = await library.list();
      return send(res, 200, { ok: true, docs: docs.length, ai: ai.ready(), model: ai.menu().model });
    }
    if (get && p === "/api/docs") return send(res, 200, await library.list());
    if (get && (m = p.match(/^\/api\/docs\/([\w-]+)$/))) return send(res, 200, await library.get(m[1], q));
    if (get && (m = p.match(/^\/api\/docs\/([\w-]+)\/scenes$/))) return send(res, 200, await library.scenes(m[1], q));
    if (get && (m = p.match(/^\/api\/docs\/([\w-]+)\/chapters$/))) return send(res, 200, await library.chapters(m[1]));
    if (get && (m = p.match(/^\/api\/docs\/([\w-]+)\/page\/(\d+)\.png$/))) {
      const file = await library.pageImage(m[1], m[2], q.size);
      res.writeHead(200, { "Content-Type": "image/png", "Content-Length": (await fs.promises.stat(file)).size, "Cache-Control": "private, max-age=86400" });
      return fs.createReadStream(file).pipe(res);
    }
    if (post && p === "/api/notes") return send(res, 200, await library.addNote(await readBody(req)));
    if (get && p === "/api/actions") return send(res, 200, ai.menu());
    if (post && p === "/api/ai") {
      const b = await readBody(req);
      const out = await ai.run({ action: b.action, text: await gather(b, "\n\n* * *\n\n"), extra: b.extra });
      if (b.save) for (const r of out.results) { const d = await library.addNote({ title: r.title || out.label, text: r.text }); r.doc = d.id; r.path = d.path; }
      return send(res, 200, out);
    }
    if (post && p === "/api/inspire") {
      return send(res, 200, await inspire.queries(await gather(await readBody(req), "\n\n")));
    }
    if (post && p === "/api/inspire/keep") return send(res, 200, await inspire.keep(await readBody(req)));
    // ---------- files ----------
    if (get && p === "/api/files") return send(res, 200, await files.list(q.dir || ""));
    if (get && p === "/api/files/raw") {
      const f = await files.raw(q.path || "");
      res.writeHead(200, { "Content-Type": f.mime, "Content-Length": f.size, "Cache-Control": "no-cache" });
      return fs.createReadStream(f.full).pipe(res);
    }
    if (get && p === "/api/files/recent") {
      const n = Math.max(1, Math.min(50, parseInt(q.limit, 10) || 12));
      return send(res, 200, { files: (await files.all()).filter(f => f.kind !== "other").slice(0, n) });
    }
    if (get && p === "/api/files/search") {
      const terms = String(q.q || "").split(",").slice(0, 20), out = await library.search(terms, parseInt(q.limit, 10) || 8);
      const words = terms.map(t => t.toLowerCase().replace(/_/g, " ").trim()).filter(t => t.length >= 3);
      out.images = (await files.all(true)).filter(f => f.kind === "image" && words.some(w => f.name.toLowerCase().replace(/[_-]/g, " ").includes(w))).slice(0, 8);
      return send(res, 200, out);
    }
    if (post && p === "/api/files/text") return send(res, 200, await files.writeText(await readBody(req)));
    if (post && p === "/api/files/folder") return send(res, 200, await files.mkdir(await readBody(req)));
    if (post && p === "/api/files/trash") return send(res, 200, await files.trash((await readBody(req)).path));
    if (get && p === "/api/sync") {
      await room.pull();
      return send(res, 200, { ...(await files.changes(q.since)), room: room.rev() });
    }
    // ---------- room ----------
    if (get && p === "/api/room") return send(res, 200, await roomOut(await room.get()));
    if (req.method === "PUT" && p === "/api/room") {
      try { return send(res, 200, await roomOut(await room.put(await readBody(req)))); }
      catch (e) { if (e.room) return send(res, 409, { error: e.message, room: await roomOut(e.room) }); throw e; }
    }
    send(res, 404, { error: "Not found" });
  }

  return async (req, res) => {
    const t = Date.now();
    try { await route(req, res); }
    catch (e) {
      if (!e.status) log("error " + req.method + " " + req.url + ": " + (e.stack || e));
      if (!res.headersSent) send(res, e.status || 500, { error: e.status ? e.message : "Server error" });
    }
    if (Date.now() - t > 1000) log(`${req.method} ${req.url.slice(0, 80)} ${Date.now() - t}ms`);
  };
}

if (require.main === module) {
  const port = Number(process.env.PORT || 3490), host = process.env.HOST || "127.0.0.1";
  http.createServer(createApp()).listen(port, host, () => console.log(`storypinner server on http://${host}:${port}`));
}

module.exports = { createApp };
