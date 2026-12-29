import { tool } from "@opencode-ai/plugin"
import { execFile } from "node:child_process"
import { mkdtemp, readdir, readFile, rm, stat } from "node:fs/promises"
import os from "node:os"
import path from "node:path"
import { promisify } from "node:util"

const run = promisify(execFile)

const MIME: Record<string, string> = {
  ".mp4": "video/mp4",
  ".m4v": "video/mp4",
  ".webm": "video/webm",
  ".mov": "video/quicktime",
  ".mkv": "video/x-matroska",
  ".avi": "video/x-msvideo",
}

const DEFAULT_QUESTION =
  "Describe what happens in this video step by step and quote any text you can read. Say when something is unreadable instead of guessing."

type Connection = { baseURL: string; apiKey: string; model: string }

function stripJsonComments(text: string): string {
  return text.replace(/^\s*\/\/.*$/gm, "")
}

function resolveEnvReferences(value: unknown): string | undefined {
  if (typeof value !== "string") return undefined
  return value.replace(/\{env:([A-Za-z0-9_]+)\}/g, (_match, name: string) => process.env[name] ?? "")
}

async function readConnection(): Promise<Connection> {
  const env = process.env
  if (env.LOCAL_CODER_BASE_URL && env.LOCAL_CODER_API_KEY) {
    return { baseURL: env.LOCAL_CODER_BASE_URL, apiKey: env.LOCAL_CODER_API_KEY, model: env.LOCAL_CODER_MODEL ?? "local-coder" }
  }
  const configPath = env.OPENCODE_CONFIG ?? path.join(os.homedir(), ".config", "opencode", "opencode.json")
  const config = JSON.parse(stripJsonComments(await readFile(configPath, "utf8")))
  const [providerId, modelId] = String(config.model ?? "").split("/")
  const provider = config.provider?.[providerId] ?? Object.values<any>(config.provider ?? {})[0]
  const baseURL = resolveEnvReferences(provider?.options?.baseURL ?? provider?.api)
  const apiKey = resolveEnvReferences(provider?.options?.apiKey) || env.LOCAL_CODEX_API_KEY
  if (!baseURL) throw new Error(`no baseURL for the local model in ${configPath}`)
  if (!apiKey) {
    throw new Error(`no API key: the opencode config references an environment variable that is not set. Set it (e.g. LOCAL_CODEX_API_KEY) and restart opencode.`)
  }
  return { baseURL, apiKey, model: modelId || Object.keys(provider.models ?? {})[0] || "local-coder" }
}

let ffmpegFound: string | undefined

async function works(command: string): Promise<boolean> {
  try {
    await run(command, ["-version"])
    return true
  } catch {
    return false
  }
}

async function wingetCandidates(): Promise<string[]> {
  const local = process.env.LOCALAPPDATA
  if (process.platform !== "win32" || !local) return []
  const found = [path.join(local, "Microsoft", "WinGet", "Links", "ffmpeg.exe")]
  const packages = path.join(local, "Microsoft", "WinGet", "Packages")
  for (const name of await readdir(packages).catch(() => [] as string[])) {
    if (!name.startsWith("Gyan.FFmpeg")) continue
    for (const inner of await readdir(path.join(packages, name)).catch(() => [] as string[])) {
      found.push(path.join(packages, name, inner, "bin", "ffmpeg.exe"))
    }
  }
  return found
}

async function findFfmpeg(): Promise<string | undefined> {
  if (ffmpegFound) return ffmpegFound
  const candidates = [process.env.FFMPEG_PATH, "ffmpeg", ...(await wingetCandidates())].filter((c): c is string => !!c)
  for (const command of candidates) {
    if (await works(command)) return (ffmpegFound = command)
  }
  for (const python of ["python", "py"]) {
    try {
      const { stdout } = await run(python, ["-c", "import imageio_ffmpeg;print(imageio_ffmpeg.get_ffmpeg_exe())"])
      const exe = stdout.trim()
      if (exe && (await works(exe))) return (ffmpegFound = exe)
    } catch {}
  }
  return undefined
}

function installCommand(): string {
  if (process.platform === "win32") return "winget install --id Gyan.FFmpeg -e"
  if (process.platform === "darwin") return "brew install ffmpeg"
  return "sudo apt install ffmpeg"
}

async function probeSeconds(ffmpeg: string, file: string): Promise<number | undefined> {
  try {
    await run(ffmpeg, ["-hide_banner", "-i", file])
  } catch (error: any) {
    const match = /Duration: (\d+):(\d+):(\d+(?:\.\d+)?)/.exec(String(error.stderr ?? ""))
    if (match) return Number(match[1]) * 3600 + Number(match[2]) * 60 + Number(match[3])
  }
  return undefined
}

function clock(seconds: number): string {
  const whole = Math.floor(seconds)
  const minutes = Math.floor(whole / 60)
  const rest = String(whole % 60).padStart(2, "0")
  return `${minutes}:${rest}`
}

export default tool({
  description:
    "Watch a local video file (mp4, webm, mov, mkv, avi) with the local vision model and answer a question about it. " +
    "Use this whenever the user asks to explain, watch, describe or summarize a video file, because videos cannot be attached to the chat. " +
    "Do not transcribe the audio or run graphify/whisper for this: that captures only speech, not what is on screen. " +
    "The model gets a fixed picture budget per call, so a long video is seen at low resolution and fast actions or small text can be missed or misread. " +
    "When a detail is unclear or you need to look closer, call this tool again with start_seconds and end_seconds around that moment: " +
    "a short segment is analysed at much higher resolution. Use fps to trade frames for sharpness (lower = sharper but fewer frames, higher = more frames but blurrier). " +
    "Show the tool's answer to the user in full instead of shortening it, and say when something could not be read.",
  args: {
    path: tool.schema.string().describe("Path to the video file. Relative paths are resolved against the project directory."),
    question: tool.schema.string().optional().describe("What to find out about the video. Defaults to a step-by-step description."),
    start_seconds: tool.schema
      .number()
      .min(0)
      .optional()
      .describe("Only look at the video from this second on. Needs ffmpeg. The answer reports the video length."),
    end_seconds: tool.schema
      .number()
      .positive()
      .optional()
      .describe("Only look at the video up to this second. Needs ffmpeg. Must be greater than start_seconds."),
    fps: tool.schema
      .number()
      .min(0.1)
      .max(8)
      .optional()
      .describe("Frames per second to sample (default about 2). The picture budget is fixed, so more fps means less detail per frame."),
    max_tokens: tool.schema.number().optional().describe("Longest answer in tokens (default 1500)."),
  },
  async execute(args, context) {
    const file = path.resolve(context.directory, args.path)
    const extension = path.extname(file).toLowerCase()
    const mime = MIME[extension]
    if (!mime) return `Not a supported video type: ${extension || "(no extension)"}. Supported: ${Object.keys(MIME).join(", ")}`

    const limitMb = Number(process.env.LOCAL_CODER_MAX_VIDEO_MB ?? 30)
    const info = await stat(file).catch(() => undefined)
    if (!info?.isFile()) return `File not found: ${file}`

    const wantsSegment = args.start_seconds !== undefined || args.end_seconds !== undefined
    const ffmpeg = await findFfmpeg()
    const length = ffmpeg ? await probeSeconds(ffmpeg, file) : undefined

    let sendPath = file
    let scratch: string | undefined
    let scope = "the whole video"
    let context_note = ""
    try {
      if (wantsSegment) {
        if (!ffmpeg) {
          return (
            "Cutting a segment needs ffmpeg, which is not installed on this machine. Ask the user for permission, then install it by running: " +
            `${installCommand()} ` +
            "(one-time; it can take several minutes on a slow connection). After it finishes call this tool again; if ffmpeg is still not found, " +
            "restart opencode so PATH is refreshed, or set the FFMPEG_PATH environment variable to the full path of the ffmpeg executable. " +
            "Calling this tool without start_seconds/end_seconds works without ffmpeg."
          )
        }
        const start = args.start_seconds ?? 0
        const end = Math.min(args.end_seconds ?? length ?? Infinity, length ?? Infinity)
        if (!Number.isFinite(end)) return "Could not read the video length; give end_seconds explicitly."
        if (!(end > start)) {
          return `Invalid range ${start}s to ${end}s${length !== undefined ? `; the video is ${length.toFixed(1)} s (${clock(length)}) long` : ""}.`
        }
        scratch = await mkdtemp(path.join(os.tmpdir(), "describe-video-"))
        sendPath = path.join(scratch, "segment.mp4")
        await run(ffmpeg, [
          "-hide_banner", "-loglevel", "error", "-y",
          "-ss", String(start), "-i", file, "-t", String(end - start),
          "-an", "-vf", "scale=trunc(iw/2)*2:trunc(ih/2)*2",
          "-c:v", "libx264", "-preset", "veryfast", "-crf", "23", "-pix_fmt", "yuv420p", "-movflags", "+faststart",
          sendPath,
        ])
        scope = `${start.toFixed(1)}s to ${end.toFixed(1)}s (${clock(start)} to ${clock(end)})`
        context_note = `This clip is the part of a longer video from ${start.toFixed(1)} s to ${end.toFixed(1)} s. If you mention a time, add ${start.toFixed(1)} s to the time inside the clip. `
      }

      const sendInfo = await stat(sendPath)
      if (sendInfo.size > limitMb * 1024 * 1024) {
        return `Video is ${(sendInfo.size / 1048576).toFixed(1)} MB, over the ${limitMb} MB limit. Use start_seconds/end_seconds to send a shorter part, or compress it first.`
      }

      const connection = await readConnection()
      context.metadata({ title: `Watching ${path.basename(file)} (${scope})` })
      const video = (await readFile(sendPath)).toString("base64")
      const response = await fetch(`${connection.baseURL.replace(/\/+$/, "")}/chat/completions`, {
        method: "POST",
        signal: context.abort,
        headers: { "Content-Type": "application/json", Authorization: `Bearer ${connection.apiKey}` },
        body: JSON.stringify({
          model: connection.model,
          max_tokens: args.max_tokens ?? 1500,
          temperature: 0.2,
          chat_template_kwargs: { enable_thinking: false },
          ...(args.fps !== undefined ? { media_io_kwargs: { video: { fps: args.fps } } } : {}),
          messages: [
            {
              role: "user",
              content: [
                { type: "text", text: context_note + (args.question?.trim() || DEFAULT_QUESTION) },
                { type: "video_url", video_url: { url: `data:${mime};base64,${video}` } },
              ],
            },
          ],
        }),
      })
      if (!response.ok) return `The vision model rejected the video (HTTP ${response.status}): ${(await response.text()).slice(0, 400)}`
      const data: any = await response.json()
      const answer = data.choices?.[0]?.message?.content?.trim()
      if (!answer) return "The vision model returned no answer."
      const truncated = data.choices[0].finish_reason === "length" ? "\n\n[answer was cut off at the token limit]" : ""
      const footer =
        `\n\n[Analysed ${scope}` +
        (length !== undefined ? ` of a ${length.toFixed(1)} s (${clock(length)}) video` : "") +
        `; sampling ${args.fps !== undefined ? `${args.fps} fps` : "default (about 2 fps)"}. ` +
        "To look closer at a moment, call again with start_seconds/end_seconds.]"
      return {
        title: `Watched ${path.basename(file)} (${scope})`,
        output: `${answer}${truncated}${footer}`,
        metadata: { promptTokens: data.usage?.prompt_tokens, sizeMb: Number((sendInfo.size / 1048576).toFixed(1)), lengthSeconds: length },
      }
    } finally {
      if (scratch) await rm(scratch, { recursive: true, force: true })
    }
  },
})
