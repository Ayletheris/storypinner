// the 3D room: which cards are in it and where. kept in <library>/.storypinner/room.json and mirrored as
// <library>/Room.canvas, an Obsidian JSON Canvas (https://jsoncanvas.org), so Obsidian and the Soft Shape whiteboard
// show the room in 2D and can change it:
// - the room is unrolled like a cylinder around the spot you started on: left/right = angle (1 radian = 1000 px,
//   so at 1 m away 1 px is about 1 mm), up/down = height (1 m = 1000 px, eye height 1.5 m at y 0)
// - how far a card is from you is not in 2D; it is kept in room.json (new cards from the canvas come at 1 m)
// - card from a file = file node, text card (scene, unsaved answer, note) = text node, "came from" = edge "e-<id>",
//   a wire you drew by hand = edge "w-<from>-<to>" (any line drawn in Obsidian / on the whiteboard between two cards
//   becomes a wire too), the AI chain = orange edges "c-<id>". groups and other nodes made in Obsidian are kept as they are
const fs = require("node:fs");
const fsp = require("node:fs/promises");
const path = require("node:path");
const crypto = require("node:crypto");

const PX = 1000, EYE = 1.5, CARD_W = 200, CARD_H = 260;
const COLORS = { answer: "6", path: "6", scene: "4", note: "5" };
const { fail } = require("./fail");
const { writeAtomic } = require("./files");
const rid = () => crypto.randomBytes(6).toString("base64url");
const num = v => (Number.isFinite(Number(v)) ? Number(v) : 0);
const vec = v => Array.isArray(v) && v.length === 3 ? v.map(num) : null;

function createRoom({ dir, files, canvasName = "Room.canvas", log = () => {} }) {
  const stateDir = path.join(dir, ".storypinner"), stateFile = path.join(stateDir, "room.json"), canvasFile = path.join(dir, canvasName);
  fs.mkdirSync(stateDir, { recursive: true });
  let room;
  try { room = JSON.parse(fs.readFileSync(stateFile, "utf8")); } catch { room = null; }
  if (!room || !Array.isArray(room.cards)) room = { rev: 1, center: null, front: 0, cards: [], chain: [], extra: { nodes: [], edges: [] }, canvasMtime: 0 };
  room.extra ||= { nodes: [], edges: [] };

  const saveState = () => {
    const tmp = stateFile + ".tmp";
    fs.writeFileSync(tmp, JSON.stringify(room, null, 1));
    fs.renameSync(tmp, stateFile);
  };

  // ---------- 3D <-> 2D ----------
  const center = () => room.center || [0, 0, 0];
  function to2d(c) {
    const [cx, , cz] = center(), [x, y, z] = c.pos || [0, EYE, 1];
    let a = Math.atan2(x - cx, z - cz) - room.front;
    a = Math.atan2(Math.sin(a), Math.cos(a)); // -pi..pi, the seam is right behind where you started
    const w = c.w || CARD_W, h = c.h || CARD_H;
    return { x: Math.round(a * PX - w / 2), y: Math.round(-(y - EYE) * PX - h / 2), width: w, height: h };
  }
  function to3d(node, dist) {
    const [cx, , cz] = center(), a = (node.x + node.width / 2) / PX + room.front, y = EYE - (node.y + node.height / 2) / PX;
    return [cx + Math.sin(a) * dist, y, cz + Math.cos(a) * dist].map(v => Math.round(v * 1000) / 1000);
  }
  const distOf = c => { const [cx, , cz] = center(); return c.pos ? Math.hypot(c.pos[0] - cx, c.pos[2] - cz) || 1 : 1; };

  // ---------- writing the canvas ----------
  function canvas() {
    const ids = new Set(room.cards.map(c => c.id));
    const nodes = room.cards.map(c => {
      const n = { id: c.id, ...to2d(c) };
      if (c.path) Object.assign(n, { type: "file", file: c.path });
      else Object.assign(n, { type: "text", text: (c.title ? "## " + c.title + "\n\n" : "") + (c.text || "") });
      if (COLORS[c.kind]) n.color = COLORS[c.kind];
      return n;
    });
    const edges = [];
    for (const c of room.cards) if (c.parent && ids.has(c.parent)) edges.push({ id: "e-" + c.id, fromNode: c.parent, fromSide: "right", toNode: c.id, toSide: "left" });
    for (const c of room.cards) for (const to of c.links || []) if (ids.has(to)) edges.push({ id: c.wires?.[to] || "w-" + c.id + "-" + to, fromNode: c.id, toNode: to, color: "3" });
    const chain = room.chain.filter(id => ids.has(id));
    for (let i = 1; i < chain.length; i++) edges.push({ id: "c-" + chain[i], fromNode: chain[i - 1], fromSide: "top", toNode: chain[i], toSide: "top", color: "2", label: "chain " + (i + 1) });
    const keep = new Set([...ids, ...room.extra.nodes.map(n => n.id)]);
    return { nodes: [...room.extra.nodes, ...nodes], edges: [...edges, ...room.extra.edges.filter(e => keep.has(e.fromNode) && keep.has(e.toNode))] };
  }
  async function writeCanvas() {
    await writeAtomic(canvasFile, JSON.stringify(canvas(), null, "\t"));
    room.canvasMtime = Math.round((await fsp.stat(canvasFile)).mtimeMs);
    saveState();
    await files.scan(true);
  }

  // ---------- reading the canvas back (changed in Obsidian or on the whiteboard) ----------
  async function pull() {
    let st; try { st = await fsp.stat(canvasFile); } catch { return false; }
    if (Math.round(st.mtimeMs) === room.canvasMtime) return false;
    let j; try { j = JSON.parse(await fsp.readFile(canvasFile, "utf8")); } catch { log("Room.canvas is not valid JSON, left alone"); return false; }
    const byId = new Map(room.cards.map(c => [c.id, c])), cards = [], extra = { nodes: [], edges: [] };
    for (const n of Array.isArray(j.nodes) ? j.nodes : []) {
      if (!n || typeof n.id !== "string") continue;
      const node = { ...n, x: num(n.x), y: num(n.y), width: num(n.width) || CARD_W, height: num(n.height) || CARD_H };
      const old = byId.get(n.id);
      let c;
      if (n.type === "file" && typeof n.file === "string" && !/\.canvas$/i.test(n.file)) {
        try { files.resolve(n.file); } catch { extra.nodes.push(n); continue; } // a file outside the library or gone: keep the node only
        c = old ? { ...old, path: n.file, text: undefined } : { id: n.id, kind: "file", path: n.file, title: path.basename(n.file).replace(/\.[^.]+$/, "") };
      } else if (n.type === "text") {
        const t = String(n.text || ""), m = /^#{1,6}\s+(.+)\n*/.exec(t);
        c = old && !old.path ? { ...old } : { id: n.id, kind: old?.kind && old.kind !== "file" ? old.kind : "note" };
        c.title = m ? m[1].trim() : ""; c.text = m ? t.slice(m[0].length) : t; delete c.path;
      } else { extra.nodes.push(n); continue; }
      c.pos = to3d(node, old ? distOf(old) : 1); c.w = node.width; c.h = node.height;
      cards.push(c);
    }
    // lines between two cards: "e-<id>" = came from, the rest = wires (the edge id is kept so Obsidian keeps its line)
    for (const c of cards) { delete c.parent; delete c.links; delete c.wires; }
    const cardIds = new Set(cards.map(c => c.id)), byNew = new Map(cards.map(c => [c.id, c]));
    for (const e of Array.isArray(j.edges) ? j.edges : []) {
      if (!e || typeof e.id !== "string") continue;
      if (e.id.startsWith("c-")) continue; // chain lines are drawn from room.chain
      if (!cardIds.has(e.fromNode) || !cardIds.has(e.toNode) || e.fromNode === e.toNode) { extra.edges.push(e); continue; }
      if (e.id === "e-" + e.toNode) { byNew.get(e.toNode).parent = e.fromNode; continue; }
      const from = byNew.get(e.fromNode);
      if ((from.links ||= []).includes(e.toNode) || byNew.get(e.toNode).links?.includes(e.fromNode)) continue;
      from.links.push(e.toNode);
      if (e.id !== "w-" + e.fromNode + "-" + e.toNode) (from.wires ||= {})[e.toNode] = e.id;
    }
    room.cards = cards;
    room.chain = room.chain.filter(id => cardIds.has(id));
    room.extra = extra;
    room.canvasMtime = Math.round(st.mtimeMs);
    room.rev++;
    saveState();
    log(`Room.canvas changed outside: ${cards.length} cards`);
    return true;
  }

  // ---------- the app's side ----------
  function clean(c) {
    if (!c || typeof c !== "object") fail("Bad card");
    const out = { id: /^[\w-]{1,40}$/.test(c.id || "") ? c.id : rid(), kind: String(c.kind || (c.path ? "file" : "note")).slice(0, 20), pos: vec(c.pos) || [0, EYE, 1] };
    if (c.path) { out.path = files.resolve(String(c.path)).rel; }
    else { out.text = String(c.text || "").slice(0, 100_000); }
    if (c.title) out.title = String(c.title).slice(0, 200);
    if (c.parent) out.parent = String(c.parent).slice(0, 40);
    if (Array.isArray(c.links)) {
      const links = [...new Set(c.links.map(String).filter(id => /^[\w-]{1,40}$/.test(id) && id !== out.id))].slice(0, 50);
      if (links.length) out.links = links;
    }
    if (c.w) out.w = Math.max(50, Math.min(4000, num(c.w)));
    if (c.h) out.h = Math.max(50, Math.min(4000, num(c.h)));
    return out;
  }

  async function get() {
    await pull();
    return { rev: room.rev, center: room.center, front: room.front, chain: room.chain, cards: room.cards };
  }

  // the whole room from the app. base = the rev it started from; someone else changed it meanwhile = 409 + the room now
  async function put(b = {}) {
    await pull();
    if (Number(b.base) !== room.rev) { const e = new Error("The room changed meanwhile"); e.status = 409; e.room = await get(); throw e; }
    if (!Array.isArray(b.cards) || b.cards.length > 500) fail("Bad cards");
    if (!room.center && vec(b.center)) { room.center = vec(b.center); room.front = num(b.front); }
    const old = new Map(room.cards.map(c => [c.id, c]));
    room.cards = b.cards.map(c => { const n = clean(c), o = old.get(n.id); if (o?.w && !n.w) n.w = o.w; if (o?.h && !n.h) n.h = o.h; if (o?.wires && n.links) n.wires = o.wires; return n; });
    const ids = new Set(room.cards.map(c => c.id));
    for (const c of room.cards) if (c.links) { c.links = c.links.filter(id => ids.has(id)); if (!c.links.length) delete c.links; }
    room.chain = (Array.isArray(b.chain) ? b.chain : []).map(String).filter(id => ids.has(id));
    room.rev++;
    await writeCanvas();
    return get();
  }

  return { get, put, pull, rev: () => room.rev, canvasName };
}

module.exports = { createRoom };
