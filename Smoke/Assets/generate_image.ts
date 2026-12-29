import { tool } from "@opencode-ai/plugin"
import { execFile } from "node:child_process"
import { mkdir, readFile, stat, writeFile } from "node:fs/promises"
import os from "node:os"
import path from "node:path"
import { promisify } from "node:util"

const run = promisify(execFile)

const SIZES = ["512x512", "768x768", "512x768", "768x512"] as const
const SECONDS_PER_SIZE: Record<(typeof SIZES)[number], number> = {
  "512x512": 110,
  "768x768": 215,
  "512x768": 160,
  "768x512": 160,
}
const REQUEST_LIMIT_MS = 15 * 60 * 1000

const VECTOR_STYLE =
  "flat vector illustration, bold simple shapes, solid colors, limited palette, clean edges, plain white background, no gradients, no shadows, no text"

const DETAIL = {
  low: { filter_speckle: 12, color_precision: 4, layer_difference: 32 },
  medium: { filter_speckle: 8, color_precision: 5, layer_difference: 24 },
  high: { filter_speckle: 4, color_precision: 6, layer_difference: 16 },
} as const

const TRACE_SCRIPT = [
  "import sys, json, vtracer",
  "o = json.loads(sys.argv[3])",
  "vtracer.convert_image_to_svg_py(sys.argv[1], sys.argv[2], colormode='color', hierarchical='stacked', mode='spline',",
  "  filter_speckle=o['filter_speckle'], color_precision=o['color_precision'], layer_difference=o['layer_difference'],",
  "  corner_threshold=60, length_threshold=4.0, max_iterations=10, splice_threshold=45, path_precision=3)",
].join("\n")

type Connection = { baseURL: string; apiKey: string; model: string }

let tracerPython: string | undefined

async function findTracerPython(): Promise<{ python?: string; anyPython: boolean }> {
  if (tracerPython) return { python: tracerPython, anyPython: true }
  let anyPython = false
  for (const candidate of [process.env.LOCAL_IMAGE_PYTHON, "python", "py"].filter((c): c is string => !!c)) {
    try {
      await run(candidate, ["--version"])
      anyPython = true
      await run(candidate, ["-c", "import vtracer"])
      return { python: (tracerPython = candidate), anyPython }
    } catch {}
  }
  return { anyPython }
}

function dropBackground(svg: string, width: number, height: number): string {
  const first = /<path d="([^"]*)" fill="(#[0-9a-fA-F]{6})"[^>]*\/>\s*/.exec(svg)
  if (!first) return svg
  const [red, green, blue] = [1, 3, 5].map((i) => parseInt(first[2].slice(i, i + 2), 16))
  const nearWhite = Math.min(red, green, blue) >= 235
  const coversCanvas = first[1].includes(`${width} ${height}`) && first[1].includes(`${width} 0`) && first[1].includes(`0 ${height}`)
  return nearWhite && coversCanvas ? svg.replace(first[0], "") : svg
}

function stripJsonComments(text: string): string {
  return text.replace(/^\s*\/\/.*$/gm, "")
}

function resolveEnvReferences(value: unknown): string | undefined {
  if (typeof value !== "string") return undefined
  return value.replace(/\{env:([A-Za-z0-9_]+)\}/g, (_match, name: string) => process.env[name] ?? "")
}

async function readConnection(): Promise<Connection> {
  const env = process.env
  const model = env.LOCAL_IMAGE_MODEL ?? "local-image"
  if (env.LOCAL_CODER_BASE_URL && env.LOCAL_CODER_API_KEY) {
    return { baseURL: env.LOCAL_CODER_BASE_URL, apiKey: env.LOCAL_CODER_API_KEY, model }
  }
  const configPath = env.OPENCODE_CONFIG ?? path.join(os.homedir(), ".config", "opencode", "opencode.json")
  const config = JSON.parse(stripJsonComments(await readFile(configPath, "utf8")))
  const [providerId] = String(config.model ?? "").split("/")
  const provider = config.provider?.[providerId] ?? Object.values<any>(config.provider ?? {})[0]
  const baseURL = resolveEnvReferences(provider?.options?.baseURL ?? provider?.api)
  const apiKey = resolveEnvReferences(provider?.options?.apiKey) || env.LOCAL_CODEX_API_KEY
  if (!baseURL) throw new Error(`no baseURL for the local server in ${configPath}`)
  if (!apiKey) {
    throw new Error("no API key: the opencode config references an environment variable that is not set. Set it (e.g. LOCAL_CODEX_API_KEY) and restart opencode.")
  }
  return { baseURL, apiKey, model }
}

function slug(prompt: string): string {
  const words = prompt.toLowerCase().replace(/[^a-z0-9]+/g, " ").trim().split(" ").slice(0, 6).join("-")
  return words || "image"
}

function stamp(now: Date): string {
  const pad = (n: number) => String(n).padStart(2, "0")
  return `${now.getFullYear()}${pad(now.getMonth() + 1)}${pad(now.getDate())}-${pad(now.getHours())}${pad(now.getMinutes())}${pad(now.getSeconds())}`
}

async function freePath(wanted: string): Promise<string> {
  const { dir, name, ext } = path.parse(wanted)
  let candidate = wanted
  for (let n = 2; await stat(candidate).then(() => true, () => false); n++) candidate = path.join(dir, `${name}-${n}${ext}`)
  return candidate
}

export default tool({
  description:
    "Generate a picture from a text description with the local image model (FLUX.1-schnell running on the server CPU) and save it in the project. " +
    "Use it only when the user asks for an image, picture or illustration. It is slow and handles one image at a time: about 2 minutes for 512x512 and 3.5 minutes for 768x768, so tell the user it will take a couple of minutes. " +
    "Write the prompt in English as one rich sentence: subject, setting, lighting, camera or art style (for example 'a grip truck loaded with lighting stands at dawn, photorealistic'). " +
    "Short words inside the picture usually render correctly. There is no negative prompt. " +
    "format 'png' (default) saves a PNG. format 'svg' asks for a flat vector style illustration and traces it into a scalable SVG (saved next to the PNG): use it for icons, logos, diagrams and flat illustrations when the user wants SVG or a vector. " +
    "A photographic scene traced to SVG becomes a large poster-style file, so tell the user that if they ask for an SVG of something photorealistic. " +
    "SVG needs the Python package vtracer on this computer; if the tool reports it missing, ask the user for permission and run the command it prints, then call the tool again. " +
    "Show the user the saved path(s).",
  args: {
    prompt: tool.schema.string().min(3).describe("What the picture should show, in English."),
    size: tool.schema
      .enum(SIZES)
      .optional()
      .describe("Width x height in pixels. Default 512x512. Larger sizes take much longer and 1024 px is not supported."),
    format: tool.schema
      .enum(["png", "svg"])
      .optional()
      .describe("png (default) or svg. svg generates a flat vector style picture and traces it to an SVG file; the PNG is kept next to it."),
    detail: tool.schema
      .enum(["low", "medium", "high"])
      .optional()
      .describe("Only for svg: how many shapes the trace keeps. medium (default) suits flat art; high keeps more detail and makes a bigger file."),
    transparent_background: tool.schema
      .boolean()
      .optional()
      .describe("Only for svg: remove the plain white background shape so the SVG is transparent. Default false, because it also removes white parts of the subject that share the background color (for example a white board); use it only for subjects with no white areas."),
    output: tool.schema
      .string()
      .optional()
      .describe("Where to save, relative to the project folder, ending in .png (or .svg with format svg). Default generated-images/<words-from-prompt>-<timestamp>. An existing file is never overwritten."),
  },
  async execute(args, context) {
    const size = args.size ?? "512x512"
    const wantSvg = args.format === "svg"
    const connection = await readConnection()

    const defaultBase = path.join("generated-images", `${slug(args.prompt)}-${stamp(new Date())}`)
    const wantedOutput = path.resolve(context.directory, args.output ?? `${defaultBase}.${wantSvg ? "svg" : "png"}`)
    const extension = path.extname(wantedOutput).toLowerCase()
    if (extension !== ".png" && !(wantSvg && extension === ".svg")) {
      return `The output file must end in .png${wantSvg ? " or .svg" : ""} (got ${path.basename(wantedOutput)}).`
    }
    const pngWanted = extension === ".png" ? wantedOutput : wantedOutput.slice(0, -extension.length) + ".png"

    let python: string | undefined
    if (wantSvg) {
      const found = await findTracerPython()
      python = found.python
      if (!python) {
        return found.anyPython
          ? "SVG output needs the Python package vtracer, which is not installed. Ask the user for permission, then run: python -m pip install --user vtracer. After it finishes call this tool again (nothing was generated yet)."
          : "SVG output needs Python with the vtracer package, and no Python was found on this computer. Install Python 3 first, then run: python -m pip install --user vtracer. Calling the tool with format png works without it (nothing was generated yet)."
      }
    }

    const prompt = wantSvg && !/\bvector\b/i.test(args.prompt) ? `${args.prompt}, ${VECTOR_STYLE}` : args.prompt
    context.metadata({ title: `Generating ${size} ${wantSvg ? "vector " : ""}image (about ${Math.round((SECONDS_PER_SIZE[size] / 60) * 10) / 10} min)` })
    const started = Date.now()
    const response = await fetch(`${connection.baseURL.replace(/\/+$/, "")}/images/generations`, {
      method: "POST",
      signal: AbortSignal.any([context.abort, AbortSignal.timeout(REQUEST_LIMIT_MS)]),
      headers: { "Content-Type": "application/json", Authorization: `Bearer ${connection.apiKey}` },
      body: JSON.stringify({ model: connection.model, prompt, n: 1, size, response_format: "b64_json" }),
    })
    if (!response.ok) {
      const detail = (await response.text()).slice(0, 400)
      const hint = response.status === 400 && /model/i.test(detail) ? " (the gateway may not have the local-image model)" : ""
      return `The image server rejected the request (HTTP ${response.status})${hint}: ${detail}`
    }

    const data: any = await response.json()
    const item = data.data?.[0]
    let bytes: Buffer | undefined
    if (item?.b64_json) bytes = Buffer.from(item.b64_json, "base64")
    else if (item?.url) bytes = Buffer.from(await (await fetch(item.url)).arrayBuffer())
    if (!bytes?.length) return "The image server returned no image."

    const pngPath = await freePath(pngWanted)
    await mkdir(path.dirname(pngPath), { recursive: true })
    await writeFile(pngPath, bytes)

    let svgPath: string | undefined
    let svgNote = ""
    if (wantSvg && python) {
      svgPath = await freePath(extension === ".svg" ? wantedOutput : pngPath.slice(0, -4) + ".svg")
      try {
        await run(python, ["-c", TRACE_SCRIPT, pngPath, svgPath, JSON.stringify(DETAIL[args.detail ?? "medium"])])
        let svg = await readFile(svgPath, "utf8")
        if (args.transparent_background === true) {
          const [width, height] = size.split("x").map(Number)
          svg = dropBackground(svg, width, height)
          await writeFile(svgPath, svg)
        }
        svgNote = ` SVG: ${path.relative(context.directory, svgPath)} (${(Buffer.byteLength(svg) / 1024).toFixed(0)} KB, ${(svg.match(/<path/g) ?? []).length} shapes).`
      } catch (error: any) {
        svgPath = undefined
        svgNote = ` The PNG was saved but tracing to SVG failed: ${String(error.stderr ?? error.message).slice(0, 300)}`
      }
    }

    const seconds = Math.round((Date.now() - started) / 1000)
    return {
      title: `Generated ${path.basename(svgPath ?? pngPath)}`,
      output: `Saved ${path.relative(context.directory, pngPath)} (${size}, ${(bytes.length / 1024).toFixed(0)} KB PNG, ${seconds} s).${svgNote} Prompt: ${prompt}`,
      metadata: { path: pngPath, svgPath, size, seconds },
      attachments: [{ type: "file", mime: "image/png", url: `data:image/png;base64,${bytes.toString("base64")}`, filename: path.basename(pngPath) }],
    }
  },
})
