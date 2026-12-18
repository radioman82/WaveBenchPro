# Your first session with an AI co-producer

[Deutsch](MCP-Anbindung.md) · [Back to WaveBench Pro](../README.md)

Start small: ask your assistant to sketch a bassline, arrange a few loops or check a mix. You bring the idea and sounds; WaveBench gives the assistant tools to work on a real project.

## 1. Put your studio in place

Extract the complete [Windows download](https://github.com/radioman82/WaveBenchPro/releases/latest) into a writable folder. Keep `WaveBenchPro.exe` and `skills/music` together. You also need an AI application that supports local MCP servers and its own configured model. WaveBench does not include a model or subscription.

## 2. Connect your assistant

Open WaveBench and choose **Werkzeuge → KI / MCP-Server**. If your AI application has a setup entry, use it and follow its prompts. Restart or reload the AI application's MCP connection afterwards.

For other compatible clients, open **Erweiterte Einstellungen / Befehle…** to find WaveBench's actual executable path. Add it as a local MCP server in your AI application:

| Setting | Enter |
| --- | --- |
| Server name | `wavebench` |
| Program | Full path to `WaveBenchPro.exe` |
| Arguments | `--mcp` |
| Connection | Local process / `stdio` |

The AI application starts its own WaveBench process. There is no port to enable, and it does not attach to an already open studio window. The default connection runs in the background. Ask the assistant to open your `.wbproj` by its full path before working on an existing project.

**Want to see the assistant's workspace?** Add `--show-ui` as a second argument. This opens a new WaveBench window for that connection and enables GUI playback control. Save any work in another instance before opening the same project here; avoid editing the same file from both instances.

### JSON example for clients that use `mcpServers`

Replace the example path with your extracted folder. Add only the `wavebench` entry to an existing configuration; keep other servers. Some clients use a different format, so use their local-server settings where available.

```json
{
  "mcpServers": {
    "wavebench": {
      "command": "C:\\Audio\\WaveBench Pro\\WaveBenchPro.exe",
      "args": ["--mcp"]
    }
  }
}
```

For a visible workspace, use `"args": ["--mcp", "--show-ui"]`. `--headless` explicitly requests background operation and takes precedence over `--show-ui`. `WaveBench.Mcp.exe` is also available for background clients, without these arguments.

## 3. Make your first idea

Ask for the available music styles and instruments first:

> “List the WaveBench music styles and my available VST3 instruments. Load the synthwave and arrangement guides, then suggest a warm bass sound.”

Then give the assistant a small, concrete task:

> “Create a project at 110 BPM, use the instrument we chose for an eight-bar bass idea and put it on its own track. Save it as a portable project at the path I give you.”

Or start with your own recordings:

> “Open this project, tell me which tracks it contains and check the mix for clipping. Ask me before changing it.”

Use full paths for your project and sample folders. The public download supports WAV, MP3, FLAC, OGG Vorbis, and Opus. VST3 instruments and effects must be installed separately and discovered in WaveBench's plugin catalog. Your client controls when tools run and which approvals it requests.

## Make it your studio

Your assistant can read the genre and production guides in `skills/music`. Try a personal guide called `my-style.md`:

```markdown
# My sound

Warm synth-pop around 110 BPM. Rounded bass, clear melodies and restrained reverb.
Use my installed VST3 instruments and WAV samples. Keep bass, drums and melody
on separate tracks. Leave headroom and save a new version before large changes.
```

Save it as UTF-8 in `skills/music`, then ask the assistant to load `my-style` before composing. Add useful lessons after listening. You can edit the file yourself or ask a client with file-writing access to help. WaveBench's `get_music_skill` tool reads these files; it does not save preferences automatically or train a model.

Local models work through compatible clients. Whether your assistant sends project information to a cloud provider depends on your client and model settings.

## If something gets in the way

- **No WaveBench tools:** Check the executable path and reload the client's connection. Moving the studio folder requires updating that path. No separately running WaveBench window is needed for background operation.
- **The assistant sees a different project:** Each connection has its own process. Ask it to open the saved project by its full path, or use `--show-ui` to see its workspace.
- **Playback is unavailable:** Background mode can analyze and render audio. GUI playback requires `WaveBenchPro.exe --mcp --show-ui`.
- **An instrument is missing:** Check the plugin scan in WaveBench, then ask the assistant to list available instruments. Installed plugins expose different preset and parameter controls.
- **Music styles are missing:** Keep `skills/music` beside the executable and try listing styles again.

More details: [MCP tools](McpTools.md) · [Music styles](../skills/music/README.md) · [User guide](UserGuide.md).
