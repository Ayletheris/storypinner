// "Inspiration images" for a text card: what to look for (picture descriptions), and keeping a picture.
// The pictures themselves come from Soft Shape (your image library, ranked there by the local CLIP model).
const { fail } = require("./fail");

// no AI: the words that come up most (and names), as 3 short searches. CLIP reads english, so these mostly hit tags
const STOP = new Set(("a an the and or but if of to in on at by for with from as is are was were be been it its this that these those " +
  "si sa se nu cu de la in din pe ce care cum un o ei ea el lui lor ii il le mai mult foarte era au fost este sunt dar iar ca sau " +
  "cand dintre spre dupa pana prin peste acum apoi inca doar tot toate fiecare nici unde aici acolo cel cea cei doua trei avea " +
  "she he they them her his their was had have not").split(" "));
function keywords(text) {
  // a name = a word never written in small letters (Ilinca), left out: the pictures don't know your characters
  const counts = new Map(), small = new Set();
  for (const m of String(text).matchAll(/[\p{L}][\p{L}'-]{2,}/gu)) {
    const w = m[0], low = w.toLowerCase();
    if (STOP.has(low) || low.length < 4) continue;
    counts.set(low, (counts.get(low) || 0) + 1);
    if (w === low) small.add(low);
  }
  const top = [...counts].sort((a, b) => b[1] - a[1] || a[0].localeCompare(b[0])).map(([w]) => w).filter(w => small.has(w)).slice(0, 9);
  const out = [];
  for (let i = 0; i < 3 && i * 3 < top.length; i++) { const words = top.slice(i * 3, i * 3 + 3); out.push({ title: words[0], text: words.join(" ") }); }
  return out;
}

function createInspire({ ai, files, softShape, fetchImpl = fetch }) {
  const base = String(softShape || "").replace(/\/+$/, "");

  async function queries(text) {
    if (!String(text || "").trim()) fail("No text to work on");
    if (ai.ready()) {
      try { const q = await ai.visual(text); if (q.length) return { by: "ai", queries: q }; } catch (e) { if (e.status === 503) throw e; }
    }
    return { by: "words", queries: keywords(text) };
  }

  // a Soft Shape picture (by id) into the shared folder, Inspiration/<title>.jpg
  async function keep(b = {}) {
    const id = String(b.image || "");
    if (!/^\d{1,12}$/.test(id)) fail("Which picture?");
    if (!base) fail("No Soft Shape address (SOFT_SHAPE_URL)", 503);
    const res = await fetchImpl(base + "/api/storypinner/image/" + id + "?size=1536", { signal: AbortSignal.timeout(60_000) });
    if (!res.ok) fail("Soft Shape did not send the picture (" + res.status + ")", 502);
    const mime = (res.headers.get("content-type") || "").split(";")[0].trim();
    const bytes = Buffer.from(await res.arrayBuffer());
    const name = (String(b.title || "").trim() || "Inspiration") + " " + id;
    return files.writeImage({ dir: String(b.dir || "Inspiration"), name, mime, bytes });
  }

  return { queries, keep };
}

module.exports = { createInspire, keywords };
