// calls to the model: any OpenAI style /chat/completions api (DeepSeek, OpenRouter, a local llama.cpp / Ollama...)
// set AI_BASE_URL, AI_KEY, AI_MODEL. the dropdown actions are in prompts.json (read again on every call)
const fs = require("node:fs");

const { fail } = require("./fail");
const MAX_INPUT = 24_000; // chars of document text sent to the model

function createAi({ baseUrl, key, model, promptsFile, fetchImpl = fetch, log = () => {} }) {
  baseUrl = String(baseUrl || "").replace(/\/+$/, "");
  const ready = () => !!(baseUrl && model && (key || /localhost|127\.0\.0\.1|host\.docker\.internal/.test(baseUrl)));

  function actions() {
    let j;
    try { j = JSON.parse(fs.readFileSync(promptsFile, "utf8")); } catch (e) { fail("prompts.json is broken: " + e.message, 500); }
    return (j.actions || []).filter(a => a && a.id && a.prompt);
  }

  // what the dropdown shows
  const menu = () => ({ ai: ready(), model: model || "", actions: actions().map(a => ({ id: a.id, label: a.label || a.id, count: a.count || 1, needsText: a.prompt.includes("{extra}") })) });

  // keep the part of the text the action needs: the end for continuing, the start + end for the rest
  function clip(text, use) {
    if (text.length <= MAX_INPUT) return text;
    if (use === "end") return "[...]\n" + text.slice(-MAX_INPUT);
    const half = MAX_INPUT / 2;
    return text.slice(0, half) + "\n[...]\n" + text.slice(-half);
  }

  async function chat(messages, opts = {}) {
    if (!ready()) fail("No AI set up: put AI_KEY (and AI_BASE_URL, AI_MODEL) in Server/.env", 503);
    const started = Date.now();
    const res = await fetchImpl(baseUrl + "/chat/completions", {
      method: "POST",
      headers: { "Content-Type": "application/json", ...(key ? { Authorization: "Bearer " + key } : {}) },
      body: JSON.stringify({ model, messages, temperature: opts.temperature ?? 0.9, max_tokens: opts.maxTokens ?? 1800, response_format: { type: "json_object" } }),
      signal: AbortSignal.timeout(120_000),
    });
    const body = await res.text();
    if (!res.ok) fail(`Model error ${res.status}: ${body.slice(0, 300)}`, 502);
    let j; try { j = JSON.parse(body); } catch { fail("Model sent something that is not JSON", 502); }
    const u = j.usage || {};
    log(`ai ${model} ${Date.now() - started}ms in=${u.prompt_tokens ?? "?"} out=${u.completion_tokens ?? "?"}`);
    return j.choices?.[0]?.message?.content || "";
  }

  // the model answers {"results":[{"title","text"}]}. if it doesnt, keep what it wrote as one card
  function parse(content, count) {
    let j;
    const m = content.match(/\{[\s\S]*\}/);
    try { j = JSON.parse(m ? m[0] : content); } catch {}
    let list = Array.isArray(j?.results) ? j.results : Array.isArray(j) ? j : null;
    if (!list) return [{ title: "", text: content.trim() }];
    list = list.map(r => typeof r === "string" ? { title: "", text: r } : { title: String(r.title || ""), text: String(r.text || r.content || "") })
      .filter(r => r.text.trim());
    return list.slice(0, Math.max(count, 1));
  }

  // run one dropdown action on a text
  async function run({ action, text, extra }) {
    const a = actions().find(x => x.id === action);
    if (!a) fail("Unknown action");
    if (a.prompt.includes("{extra}") && !String(extra || "").trim()) fail("This action needs your prompt");
    if (!String(text || "").trim()) fail("No text to work on");
    const count = Math.max(1, Math.min(8, a.count || 1));
    const prompt = a.prompt.replace("{extra}", String(extra || "").slice(0, 4000)).replace("{text}", clip(String(text), a.use));
    const system = "You help a writer inside a VR room where their texts are cards. Answer in the same language as the text. " +
      `Reply only with JSON: {"results":[{"title":"short title","text":"..."}]} with exactly ${count} item${count > 1 ? "s" : ""}. Plain text inside, no markdown.`;
    const content = await chat([{ role: "system", content: system }, { role: "user", content: prompt }], { maxTokens: 400 * count + 400 });
    return { action: a.id, label: a.label || a.id, results: parse(content, count) };
  }

  // "Inspiration images": 3 short english picture descriptions for the local image search (CLIP reads english)
  async function visual(text) {
    if (!String(text || "").trim()) fail("No text to work on");
    const system = "You help a writer find pictures in their own image library for the text below. " +
      'Reply only with JSON: {"results":[{"title":"2 or 3 words, in the language of the text","text":"..."}]} with exactly 3 items. ' +
      "text = an English description of one picture to look for, 6 to 14 words, only what is seen (place, light, colours, clothes, objects), " +
      "no names, no story events. One place, one character or look, one object or mood.";
    const content = await chat([{ role: "system", content: system }, { role: "user", content: clip(String(text), "end") }], { maxTokens: 500, temperature: 0.4 });
    return parse(content, 3).map(r => ({ title: r.title, text: r.text.replace(/\s+/g, " ").trim().slice(0, 200) }));
  }

  return { ready, menu, run, visual };
}

module.exports = { createAi };
