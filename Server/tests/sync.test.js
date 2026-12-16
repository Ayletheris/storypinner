// files, sync and the room <-> Room.canvas mirror. node --test tests/   (temp folder only)
const test = require("node:test");
const assert = require("node:assert");
const http = require("node:http");
const fs = require("node:fs");
const os = require("node:os");
const path = require("node:path");
const { createApp } = require("../server");

async function start() {
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), "sps-")), lib = path.join(dir, "lib");
  fs.mkdirSync(path.join(lib, "Stories"), { recursive: true });
  fs.mkdirSync(path.join(lib, ".obsidian"));
  fs.writeFileSync(path.join(lib, "Stories", "a.md"), "# A\n\nFirst story.");
  fs.writeFileSync(path.join(lib, "b.txt"), "Plain text b.");
  fs.writeFileSync(path.join(lib, "pic.png"), Buffer.from("89504e470d0a1a0a", "hex"));
  const server = http.createServer(createApp({ LIBRARY_DIR: lib, CACHE_DIR: path.join(dir, "cache"), AI_KEY: "" }, { log: () => {} }));
  await new Promise(r => server.listen(0, "127.0.0.1", r));
  const base = `http://127.0.0.1:${server.address().port}`;
  const req = async (p, body, method) => {
    const r = await fetch(base + p, body !== undefined ? { method: method || "POST", body: JSON.stringify(body) } : {});
    const t = r.headers.get("content-type") || "";
    return { status: r.status, body: t.includes("json") ? await r.json() : Buffer.from(await r.arrayBuffer()), type: t };
  };
  return { req, lib, close: () => { server.close(); fs.rmSync(dir, { recursive: true, force: true }); } };
}
const wait = ms => new Promise(r => setTimeout(r, ms));

test("explorer: list, raw, write, conflict, folder, trash, no hidden folders", async () => {
  const s = await start();
  try {
    const top = (await s.req("/api/files")).body;
    assert.deepStrictEqual(top.entries.map(e => e.name), ["Stories", "b.txt", "pic.png"]);
    assert.strictEqual(top.parent, null);
    assert.strictEqual(top.entries[2].kind, "image");
    const sub = (await s.req("/api/files?dir=Stories")).body;
    assert.strictEqual(sub.parent, "");
    assert.strictEqual(sub.entries[0].path, "Stories/a.md");
    const raw = await s.req("/api/files/raw?path=pic.png");
    assert.strictEqual(raw.type, "image/png");
    assert.strictEqual((await s.req("/api/files?dir=.obsidian")).status, 400);
    assert.strictEqual((await s.req("/api/files/raw?path=../x")).status, 400);

    const made = (await s.req("/api/files/text", { dir: "Stories", name: "From VR", text: "hello" })).body;
    assert.strictEqual(made.path, "Stories/From VR.md");
    const again = (await s.req("/api/files/text", { dir: "Stories", name: "From VR", text: "x" })).body;
    assert.strictEqual(again.path, "Stories/From VR 1.md");
    assert.strictEqual((await s.req("/api/files/text", { path: made.path, text: "edit", base: made.modified - 5000 })).status, 409);
    assert.strictEqual((await s.req("/api/files/text", { path: made.path, text: "edit", base: made.modified })).status, 200);
    assert.strictEqual((await s.req("/api/files/text", { path: "evil.exe", text: "x" })).status, 400);
    assert.strictEqual((await s.req("/api/files/folder", { dir: "", name: "Ideas" })).body.path, "Ideas");
    await s.req("/api/files/trash", { path: "b.txt" });
    assert.ok(fs.existsSync(path.join(s.lib, ".trash", "b.txt")));
    assert.ok(!(await s.req("/api/files")).body.entries.some(e => e.name === "b.txt"));
  } finally { s.close(); }
});

test("sync: changes made on the pc show up after the version the app has", async () => {
  const s = await start();
  try {
    const v0 = (await s.req("/api/sync")).body.version;
    fs.writeFileSync(path.join(s.lib, "Stories", "a.md"), "# A\n\nChanged on the pc, longer now.");
    fs.writeFileSync(path.join(s.lib, "new.md"), "new");
    fs.rmSync(path.join(s.lib, "b.txt"));
    await wait(1600);
    const r = (await s.req("/api/sync?since=" + v0)).body;
    assert.ok(r.version > v0);
    const by = Object.fromEntries(r.changes.map(c => [c.path, c.change]));
    assert.deepStrictEqual(by, { "Stories/a.md": "changed", "new.md": "added", "b.txt": "removed" });
    assert.deepStrictEqual((await s.req("/api/sync?since=" + r.version)).body.changes, []);
  } finally { s.close(); }
});

test("room: saved, mirrored to Room.canvas, conflicts, and Obsidian edits come back", async () => {
  const s = await start();
  try {
    let room = (await s.req("/api/room")).body;
    assert.deepStrictEqual(room.cards, []);
    // you start at (0, 1.6, 0) looking along +z; a card 1 m in front at eye height, one to the right and lower
    room = (await s.req("/api/room", {
      base: room.rev, center: [0, 1.6, 0], front: 0, chain: ["k1", "k2"],
      cards: [{ id: "k1", path: "Stories/a.md", pos: [0, 1.5, 1] }, { id: "k2", kind: "answer", title: "Path 1", text: "She runs.", parent: "k1", pos: [1, 1.2, 0] }],
    }, "PUT")).body;
    assert.strictEqual(room.cards[0].doc.name, "a");
    assert.strictEqual(room.cards[0].file.kind, "md");
    const cv = JSON.parse(fs.readFileSync(path.join(s.lib, "Room.canvas"), "utf8"));
    const n1 = cv.nodes.find(n => n.id === "k1"), n2 = cv.nodes.find(n => n.id === "k2");
    assert.deepStrictEqual([n1.type, n1.file, n1.x, n1.y], ["file", "Stories/a.md", -100, -130]);
    assert.strictEqual(n2.type, "text");
    assert.match(n2.text, /^## Path 1\n\nShe runs\./);
    assert.strictEqual(n2.x + 100, Math.round(Math.PI / 2 * 1000)); // 90 degrees to the right
    assert.strictEqual(n2.y + 130, 300);                              // 30 cm under eye height
    assert.ok(cv.edges.some(e => e.fromNode === "k1" && e.toNode === "k2" && !e.id.startsWith("c-")));
    assert.ok(cv.edges.some(e => e.id.startsWith("c-") && e.color === "2"));

    // stale base = 409 with the room as it is
    const stale = await s.req("/api/room", { base: room.rev - 1, cards: [] }, "PUT");
    assert.strictEqual(stale.status, 409);
    assert.strictEqual(stale.body.room.cards.length, 2);

    // Obsidian moves k1 left, deletes k2, adds a file node and a group
    await wait(30);
    cv.nodes = cv.nodes.filter(n => n.id !== "k2");
    cv.nodes.find(n => n.id === "k1").x = -1671; // -90 degrees: centre at -1571
    cv.nodes.push({ id: "n3", type: "file", file: "b.txt", x: -100, y: 370, width: 200, height: 260 });
    cv.nodes.push({ id: "g1", type: "group", label: "Act 1", x: -500, y: -500, width: 900, height: 900 });
    cv.edges = [{ id: "e-k1", fromNode: "n3", toNode: "k1" }, { id: "x1", fromNode: "n3", toNode: "k1" }];
    fs.writeFileSync(path.join(s.lib, "Room.canvas"), JSON.stringify(cv));
    const sync = (await s.req("/api/sync")).body;
    assert.ok(sync.room > room.rev);
    room = (await s.req("/api/room")).body;
    const k1 = room.cards.find(c => c.id === "k1"), n3 = room.cards.find(c => c.id === "n3");
    assert.strictEqual(room.cards.length, 2);
    assert.ok(Math.abs(k1.pos[0] + 1) < 0.01 && Math.abs(k1.pos[2]) < 0.01, "moved to your left, same 1 m away");
    assert.strictEqual(k1.parent, "n3"); // e-<id> = came from
    assert.deepStrictEqual(n3.links, ["k1"]); // any other line = a wire
    assert.ok(Math.abs(n3.pos[1] - 1) < 0.01 && Math.abs(n3.pos[2] - 1) < 0.01, "new card 1 m in front, 50 cm under eye height");
    assert.deepStrictEqual(room.chain, ["k1"]);
    // the group stays in the canvas when the app saves again
    room = (await s.req("/api/room", { base: room.rev, cards: room.cards, chain: room.chain }, "PUT")).body;
    assert.ok(JSON.parse(fs.readFileSync(path.join(s.lib, "Room.canvas"), "utf8")).nodes.some(n => n.id === "g1"));
  } finally { s.close(); }
});

test("wires: app links become w- edges, lines drawn in Obsidian become wires and keep their id", async () => {
  const s = await start();
  try {
    const cards = [
      { id: "aaaa1111", kind: "note", title: "One", text: "x", pos: [0, 1.5, 1] },
      { id: "bbbb2222", kind: "note", title: "Two", text: "y", pos: [0.5, 1.5, 1], parent: "aaaa1111", links: ["cccc3333", "nope", "bbbb2222"] },
      { id: "cccc3333", kind: "note", title: "Three", text: "z", pos: [-0.5, 1.5, 1] },
    ];
    const put = await s.req("/api/room", { base: 1, center: [0, 1.5, 0], front: 0, cards, chain: [] }, "PUT");
    assert.strictEqual(put.status, 200);
    assert.deepStrictEqual(put.body.cards[1].links, ["cccc3333"]); // unknown and self links dropped
    const file = path.join(s.lib, "Room.canvas");
    const cv = JSON.parse(fs.readFileSync(file, "utf8"));
    assert.ok(cv.edges.some(e => e.id === "w-bbbb2222-cccc3333" && e.fromNode === "bbbb2222" && e.toNode === "cccc3333"));
    assert.ok(cv.edges.some(e => e.id === "e-bbbb2222" && e.fromNode === "aaaa1111"));
    // in Obsidian: a new line One -> Three, and the app's wire removed
    cv.edges = cv.edges.filter(e => !e.id.startsWith("w-"));
    cv.edges.push({ id: "obsidianLine1", fromNode: "aaaa1111", toNode: "cccc3333" });
    await wait(20);
    fs.writeFileSync(file, JSON.stringify(cv));
    const r = (await s.req("/api/room")).body;
    const by = Object.fromEntries(r.cards.map(c => [c.id, c]));
    assert.deepStrictEqual(by.aaaa1111.links, ["cccc3333"]);
    assert.strictEqual(by.bbbb2222.links, undefined);
    assert.strictEqual(by.bbbb2222.parent, "aaaa1111");
    // the app saves again: the Obsidian line keeps its id
    const again = await s.req("/api/room", { base: r.rev, cards: r.cards, chain: [] }, "PUT");
    assert.strictEqual(again.status, 200);
    const cv2 = JSON.parse(fs.readFileSync(file, "utf8"));
    assert.ok(cv2.edges.some(e => e.id === "obsidianLine1" && e.fromNode === "aaaa1111" && e.toNode === "cccc3333"));
    assert.ok(!cv2.edges.some(e => e.id.startsWith("w-")));
  } finally { s.close(); }
});

test("search, recent files and folder counts", async () => {
  const s = await start();
  try {
    fs.writeFileSync(path.join(s.lib, "Stories", "Long hair girl.md"), "# Long hair\n\nShe had long hair and a red lantern.");
    fs.writeFileSync(path.join(s.lib, "lantern_night.png"), Buffer.from("89504e470d0a1a0a", "hex"));
    const top = (await s.req("/api/files")).body;
    assert.strictEqual(top.entries.find(e => e.name === "Stories").count, 2);
    const found = (await s.req("/api/files/search?q=long_hair,lantern,xy")).body;
    assert.strictEqual(found.results[0].name, "Long hair girl");
    assert.deepStrictEqual(found.results[0].hits, ["long hair", "lantern"]);
    assert.ok(found.results[0].snippet.includes("long hair"));
    assert.deepStrictEqual(found.images.map(f => f.path), ["lantern_night.png"]);
    assert.deepStrictEqual((await s.req("/api/files/search?q=")).body.results, []);
    await wait(1600); // the change scan runs at most every 1.5 s
    const recent = (await s.req("/api/files/recent?limit=2")).body.files;
    assert.strictEqual(recent.length, 2);
    assert.ok(recent.every(f => f.kind !== "other"));
    assert.ok(recent.some(f => f.path === "lantern_night.png" || f.path === "Stories/Long hair girl.md"));
  } finally { s.close(); }
});
