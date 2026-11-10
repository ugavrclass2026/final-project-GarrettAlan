# VelChat — AI Agent Reference

> **Purpose:** Operational reference for an AI agent, coding agent, or developer integrating VelChat into a Unity, Web, or WebXR project for UGA CSCI 4830/6830 (Virtual Reality, Fall 2026).
>
> **Source page:** <https://course-site.invalid/velchat/>
> **Service endpoint:** `https://velchat-server.invalid`
> **Protocol:** Socket.IO 4 over WebSocket (Engine.IO v4)
> **Authentication:** No account or API key required
> **Course uses:** Portfolio Project 2 and Demo 5

---

## 1. Agent quick reference

Use these defaults and constraints when implementing or troubleshooting VelChat:

- Connect to `https://velchat-server.invalid` with Socket.IO v4 and WebSocket transport.
- Send requests with the `chat_message` event.
- Send **one request at a time**. Wait for `ai_full_response_done` before sending the next request. Do not send requests every frame or from Unity's `Update()` loop.
- For ordinary text responses, set `force_response_type: "text"`. This prevents VelChat from interpreting requests such as “draw me a map” as image-generation requests.
- Set `voice_mode` to a voice ID to receive speech, or `""` for text-only output. The default voice is `af_heart`.
- For a persistent character/conversation, supply a stable `context_id` and set `agent_system_prompt` on the first message using that ID.
- For a one-shot application decision, use `command_mode: true` with `command_system_prompt`. Command mode has no history and no speech.
- Text arrives incrementally through `ai_partial_response`; the completed answer arrives in `ai_full_response_done.final_text`.
- Spoken output arrives as Opus `audio_frame` events: 24 kHz, mono, 20 ms per frame (480 samples). `frame_number` resets to 0 at the beginning of each sentence.
- Speech input is sent as base64 Opus packets in `opusAudioPackets`: 16 kHz, mono, 40 ms per packet (640 samples). Send at least 0.5 seconds of audio.
- Generated image/model URLs are accessible to anyone who has the URL. Do not send private information or private images.
- The service and the class share GPU resources. If all requests fail, it may be a server-side problem; report it in the class Discord.

## 2. Service overview

VelChat is the Virtual Experiences Laboratory's AI service for course projects. It can:

1. Receive typed text or recorded speech.
2. Return streamed text responses.
3. Speak responses using a selectable Kokoro voice.
4. Maintain conversation history for virtual-person personas.
5. Inspect user-supplied images.
6. Generate images.
7. Generate 3D models.
8. Return JSON-style decisions for application logic.

The service decides whether a request should receive a text answer, an image, or a 3D model unless the client specifies `force_response_type`.

### Service properties

| Property | Value |
|---|---|
| Base URL | `https://velchat-server.invalid` |
| Socket protocol | Socket.IO 4 over WebSocket |
| Engine.IO version | 4 |
| Account required | No |
| Authentication token documented | No |
| Course applications | Portfolio 2, Demo 5 |

## 3. Request lifecycle and transport

### 3.1 Connect

Use a Socket.IO client pointed at the service base URL. The documented transport is WebSocket. The Unity example explicitly sets `EIO = EngineIO.V4` and WebSocket transport.

### 3.2 Send a request

Emit `chat_message` with a JSON-like object. The primary user input field is `prompt`; when sending audio, the audio packets are used instead of typed prompt text.

### 3.3 Consume events

A normal response can produce these events:

1. `ai_thinking` — the request was accepted. For speech input, `prompt` contains the recognized transcript.
2. `ai_partial_response` — incremental text chunks. Append each `text` value in arrival order to display a live response.
3. `audio_frame` — optional spoken output, delivered in many Opus frames.
4. `ai_full_response_done` — the response is complete; `final_text` contains the complete answer.

An error is reported with `error_response` and an `error` field. The page says the conversation can continue after an error. Still, handle the error visibly and avoid treating a failed request as a successful completed response.

**Concurrency rule:** Do not issue another request until `ai_full_response_done` arrives for the current request. This is an explicit service-use rule because the GPUs are shared by the lab and the class.

### 3.4 Force a response type

`force_response_type` accepts:

- `"text"` — ordinary text response.
- `"image"` — generate an image.
- `"model"` — generate a 3D model.

Omit the field to let VelChat choose the response type. For predictable chat behavior, explicitly use `"text"`.

## 4. `chat_message` request fields

The following fields are documented by the VelChat page. Fields not needed by a request can be omitted.

| Field | Type / expected value | Purpose and behavior |
|---|---|---|
| `prompt` | String | User's text. Ignored when audio is sent. |
| `voice_mode` | String | Voice ID from the voice catalog. Use `""` for no speech. Defaults to `af_heart`. |
| `force_response_type` | `"text"`, `"image"`, or `"model"` | Explicitly select the output type. Omit to let VelChat decide. |
| `context_id` | String | Client-chosen identifier for a conversation that persists across messages and reconnects. |
| `agent_system_prompt` | String | Persona/system prompt. Used when a `context_id` is new. |
| `opusAudioPackets` | Array of base64 strings | Speech input: Opus packets, 16 kHz mono, 640 samples (40 ms) per packet. |
| `transcribe_only` | Boolean | With audio, return only the transcription in `transcription_response`. |
| `images` | Array of base64 image strings | Images for the model to inspect. Use base64 JPEG/PNG strings without a `data:` prefix. |
| `command_mode` | Boolean | Enables one-shot command mode: no history and no speech. |
| `command_system_prompt` | String | System prompt used for a command-mode request. Instruct the model to return the required machine-readable output. |

### 4.1 Basic text request

```javascript
socket.emit("chat_message", {
  prompt: "Say hello to the class in one sentence.",
  voice_mode: "af_heart",
  force_response_type: "text"
});
```

Text-only request:

```javascript
socket.emit("chat_message", {
  prompt: "Say hello to the class in one sentence.",
  voice_mode: "",
  force_response_type: "text"
});
```

## 5. Response events

| Event | Documented fields | Meaning / handling |
|---|---|---|
| `ai_thinking` | `prompt` | Request accepted. For speech, this is what VelChat heard (the transcript). |
| `ai_partial_response` | `text` | One incremental piece of the answer. Append in event order. |
| `audio_frame` | `frame`, `frame_number`, `total_frames` | One 20 ms Opus audio frame. Frame number 0 begins a new sentence. |
| `ai_full_response_done` | `final_text` | Whole answer; request is finished. Wait for this before sending another request. |
| `image_response` | `image_url` | Path for a generated image. Prefix with `https://velchat-server.invalid` to form the full URL. |
| `model_response` | `model_url` | Path for a generated GLB model. Prefix with `https://velchat-server.invalid` to form the full URL. |
| `transcription_response` | `text` | Transcript returned for a `transcribe_only` audio request. |
| `error_response` | `error` | Request or service error. Display/log the error and handle the failed request. |

### 5.1 Streaming text

Maintain an answer buffer. For every `ai_partial_response`, append `d.text`. Use `ai_full_response_done.final_text` as the authoritative complete response. The partial stream is useful for responsive UI; the done event is the completion signal.

### 5.2 Audio frame handling

- Codec: Opus.
- Sample rate: 24,000 Hz.
- Channels: 1 (mono).
- Frame duration: 20 ms.
- Samples per frame: 480.
- `frame_number == 0` begins a new sentence.
- `total_frames` indicates the number of frames in that sentence.

For Unity, the page decodes the frames with Concentus `OpusDecoder(24000, 1)` and constructs an `AudioClip` for each sentence. For browsers, the page demonstrates the WebCodecs `AudioDecoder` API.

## 6. Voice catalog

Use the voice ID as the `voice_mode` value. The page lists 28 voices:

| Accent | Voice style | Display name | `voice_mode` |
|---|---|---|---|
| American | Female | Heart | `af_heart` |
| American | Female | Alloy | `af_alloy` |
| American | Female | Aoede | `af_aoede` |
| American | Female | Bella | `af_bella` |
| American | Female | Jessica | `af_jessica` |
| American | Female | Kore | `af_kore` |
| American | Female | Nicole | `af_nicole` |
| American | Female | Nova | `af_nova` |
| American | Female | River | `af_river` |
| American | Female | Sarah | `af_sarah` |
| American | Female | Sky | `af_sky` |
| American | Male | Adam | `am_adam` |
| American | Male | Echo | `am_echo` |
| American | Male | Eric | `am_eric` |
| American | Male | Fenrir | `am_fenrir` |
| American | Male | Liam | `am_liam` |
| American | Male | Michael | `am_michael` |
| American | Male | Onyx | `am_onyx` |
| American | Male | Puck | `am_puck` |
| American | Male | Santa | `am_santa` |
| British | Female | Alice | `bf_alice` |
| British | Female | Emma | `bf_emma` |
| British | Female | Isabella | `bf_isabella` |
| British | Female | Lily | `bf_lily` |
| British | Male | Daniel | `bm_daniel` |
| British | Male | Fable | `bm_fable` |
| British | Male | George | `bm_george` |
| British | Male | Lewis | `bm_lewis` |

Notes from the page:

- The voice samples on the website were recorded through VelChat, so they demonstrate the actual output used by an application.
- The British voices use American pronunciation rules; some words may sound like a mixture of accents.
- Use `voice_mode: ""` to disable speech.

## 7. Persistent conversations and personas

### 7.1 `context_id`

A `context_id` is any client-generated string (for example, a newly generated GUID per character). It identifies a conversation, not an account.

- The first message with a new ID starts a conversation using its `agent_system_prompt`.
- Later messages with the same ID continue the same conversation and reuse server-side history.
- The conversation persists across Socket.IO reconnects, as long as the server has not restarted and the same ID is reused.
- Events for a request carry the same `context_id`, allowing one connection to handle several characters/conversations.
- Each conversation keeps its last 120 messages.
- Conversation history is forgotten when the server restarts.

Use a distinct `context_id` for each independent virtual character or conversation. Keep the ID stable when reconnecting to resume that conversation.

### 7.2 Persona request example

```javascript
socket.emit("chat_message", {
  prompt: "Who are you?",
  context_id: "shopkeeper-1",
  agent_system_prompt: "You are Mara, who runs the potion shop in a VR fantasy town. You are gruff but kind. " +
                       "Answer in one or two short spoken sentences. No lists, no markdown, no emoji.",
  force_response_type: "text",
  voice_mode: "bf_isabella",
});
```

**Speech-oriented persona guidance:** Ask personas for short spoken sentences. Kokoro reads Markdown, lists, and emoji literally, so avoid those in spoken-character system prompts unless that behavior is desired.

### 7.3 Context management events

The page documents two context-management events:

- `reset_context` with `{ context_id, system_prompt }` — starts that context over with a new system prompt.
- `delete_context` with `{ context_id }` — drops that context.

The page does not provide a detailed acknowledgement/event schema for these operations.

## 8. Speech input

Speech input replaces typed text. The client records and encodes audio, then sends the packet list through `opusAudioPackets`.

### 8.1 Required audio format

| Property | Required value |
|---|---|
| Codec | Opus |
| Sample rate | 16,000 Hz |
| Channels | 1 (mono) |
| Packet duration | 40 ms |
| Samples per packet | 640 |
| Payload encoding | Base64, one string per packet |
| Request field | `opusAudioPackets` |

Send at least **0.5 seconds** of audio. Shorter clips are usually recognized as nothing.

VelChat transcribes the audio with Whisper. The recognized words appear in `ai_thinking.prompt`, and VelChat responds to the transcript as if it had been typed.

### 8.2 Unity speech input

Use `VelVoice` from VelNet. It records the microphone and raises `encodedFrameAvailable` with one Opus packet at a time. Collect packets while the user holds the talk button. The class's `VelChatClient.cs` example implements this behavior.

### 8.3 Web speech input

Use WebCodecs `AudioEncoder` configured as follows:

```javascript
{
  codec: "opus",
  sampleRate: 16000,
  numberOfChannels: 1,
  opus: { frameDuration: 40000 }
}
```

Feed it microphone audio through an `AudioContext` running at 16 kHz. Collect encoded packets and send them as `opusAudioPackets`. The website's “Hold to talk” client demonstrates this pattern; its page source contains the implementation.

### 8.4 Transcription-only mode

Add `transcribe_only: true` to an audio request to receive only the recognized words, without a generated answer. The result is one `transcription_response` event with a `text` field. This mode is suitable for voice commands or speech-to-text input.

## 9. Command mode: structured decisions / JSON

Use command mode when the application needs a constrained decision instead of a conversational response.

Set:

- `command_mode: true`
- `command_system_prompt` to the instruction/schema for the desired output.
- `prompt` to the current situation or input.
- `voice_mode: ""` to disable speech.

Command mode is a single request with its own system prompt, **no conversation history, and no speech**. Command-mode events do not carry `context_id`.

### Example: choose an NPC action

```javascript
socket.emit("chat_message", {
  command_mode: true,
  command_system_prompt: "You control an NPC in a VR game. Reply with ONLY a JSON object: " +
    '{"action": "follow" | "wait" | "flee", "say": "<one short sentence, no emoji>"}',
  prompt: "The player waves and says: come with me, quick!",
  voice_mode: "",
});
// In ai_full_response_done:
// JSON.parse(d.final_text.match(/\{[\s\S]*\}/)[0])
```

### Robust parsing guidance

The model may wrap JSON in extra words. The page recommends extracting the text between the first `{` and last `}` before parsing, and having a default/fallback in case parsing fails. A production client should also validate the parsed object against the application's expected schema before using it. The extraction expression above can return no match; guard against that case.

## 10. Image input, image generation, and 3D model generation

### 10.1 Send an image for analysis

- Put base64-encoded JPEG or PNG strings in the `images` array.
- Do **not** include a `data:` prefix.
- Ask about the image in `prompt`.
- Scale photos down to approximately 1,000 pixels before sending.

### 10.2 Generate an image

Send `force_response_type: "image"` with a description in `prompt`.

- The page describes the generated image as 512 × 512.
- The image model is FLUX.
- Typical generation time stated by the page: about one second.
- The result arrives as `image_response` with `image_url`.
- Prefix `https://velchat-server.invalid` to the returned path to make the full URL.

### 10.3 Generate a 3D model

Send `force_response_type: "model"` with a description in `prompt`.

- The generation process takes approximately 8–10 seconds according to the page.
- The service first generates an image, then TRELLIS converts it into a mesh.
- The result arrives as `model_response` with `model_url`.
- Prefix `https://velchat-server.invalid` to the returned path to make the full URL.
- The model is a `.glb` with its texture.
- The page demonstrates loading it with three.js `GLTFLoader`; in Unity, use glTFast.

Example:

```javascript
socket.emit("chat_message", {
  prompt: "a wooden rocking chair",
  force_response_type: "model",
  voice_mode: ""
});

socket.on("model_response", d => {
  const url = "https://velchat-server.invalid" + d.model_url; // a .glb with its texture
  new GLTFLoader().load(url, gltf => scene.add(gltf.scene)); // three.js; in Unity, glTFast loads it
});
```

Progress messages such as `Generating image: processing` arrive as `ai_partial_response` while a model is being generated.

**Access warning:** Generated images and models can be opened by anyone who has their URL. Do not treat generated URLs as private storage.

## 11. Unity integration

### 11.1 Install dependencies

1. In Unity, open **Window > Package Manager**.
2. Install **SocketIOUnity** using **+ > Install package from git URL**:
   - <https://github.com/itisnajim/SocketIOUnity.git>
   - This package brings in Newtonsoft JSON.
3. Install VelNet (which provides the Concentus Opus decoder and VelVoice microphone-to-Opus support):
   - Open **Project Settings > Package Manager**.
   - Add a scoped registry named `VEL`.
   - Registry URL: <https://vel-registry.invalid>
   - Scope: `edu.uga`
   - Install package `edu.uga.engr.vel.velnet` from **My Registries**.

### 11.2 Minimal Unity client

Put this component on a GameObject with an `AudioSource`, assign that AudioSource to the `Voice` field in the Inspector, and press Play. The answer is logged to the Console and spoken one sentence at a time.

```csharp
using System.Collections.Generic;
using Concentus.Structs;                 // Opus decoder, comes with VelNet
using SocketIOClient;
using SocketIOClient.Newtonsoft.Json;
using UnityEngine;

// Ask VelChat one question: log the streamed answer and play it in a Kokoro voice.
public class VelChatHello : MonoBehaviour
{
    public string host = "https://velchat-server.invalid";
    public string question = "Say hello to the class in one sentence.";
    public string voiceName = "af_heart";        // "" turns speech off
    public AudioSource voice;

    SocketIOUnity socket;
    readonly OpusDecoder decoder = new OpusDecoder(24000, 1);
    readonly float[] pcm = new float[480];
    readonly Queue<AudioClip> sentences = new Queue<AudioClip>();
    AudioClip filling;

    class Partial { public string text; }
    class Done { public string final_text; }
    class Frame { public byte[] frame; public int frame_number; public int total_frames; }

    void Start()
    {
        socket = new SocketIOUnity(host, new SocketIOOptions
        {
            EIO = EngineIO.V4,
            Transport = SocketIOClient.Transport.TransportProtocol.WebSocket,
        });
        socket.JsonSerializer = new NewtonsoftJsonSerializer();
        socket.OnUnityThread("ai_partial_response", r => Debug.Log("partial: " + r.GetValue<Partial>().text));
        socket.OnUnityThread("ai_full_response_done", r => Debug.Log("answer: " + r.GetValue<Done>().final_text));
        socket.OnUnityThread("error_response", r => Debug.LogWarning("VelChat: " + r));
        // the spoken answer: Opus frames, 24 kHz mono, 480 samples each; frame 0 starts a new sentence
        socket.OnUnityThread("audio_frame", r =>
        {
            var f = r.GetValue<Frame>();
            if (f.frame_number == 0)
            {
                filling = AudioClip.Create("sentence", f.total_frames * 480, 1, 24000, false);
                sentences.Enqueue(filling);
            }
            int n = decoder.Decode(f.frame, 0, f.frame.Length, pcm, 0, 480);
            if (n > 0 && filling != null) filling.SetData(pcm, f.frame_number * 480);
        });
        socket.OnConnected += (s, e) => socket.Emit("chat_message", new Dictionary<string, object>
        {
            { "prompt", question },
            { "voice_mode", voiceName },
            { "force_response_type", "text" },
        });
        socket.Connect();
    }

    void Update()
    {
        // one sentence after another
        if (!voice.isPlaying && sentences.Count > 0) { voice.clip = sentences.Dequeue(); voice.Play(); }
    }

    void OnDestroy() { socket?.Disconnect(); socket?.Dispose(); }
}
```

### 11.3 Quest / Android build setting

On Meta Quest, ensure the app has `android.permission.INTERNET`. Unity adds this permission when **Internet Access** is set to **Require** in **Player Settings**.

### 11.4 Full virtual-person example

The full virtual person from Lecture 7—including push-to-talk, hands-free listening, a persona, and gestures—is in the class repository:

- [`VelChatClient.cs` — MultiInteractionExample2026](https://github.com/ugavrclass2026/MultiInteractionExample2026/blob/main/Assets/VirtualPerson/Scripts/VelChatClient.cs)

## 12. Web and WebXR integration

### 12.1 Minimal Socket.IO text client

Load Socket.IO client 4.7.5, connect using WebSocket transport, and append partial text as it arrives.

```html
<script src="https://cdn.jsdelivr.net/npm/socket.io-client@4.7.5/dist/socket.io.min.js"></script>
<script>
const socket = io("https://velchat-server.invalid", { transports: ["websocket"] });
let answer = "";
socket.on("ai_partial_response", d => { answer += d.text; console.log(answer); });
socket.on("ai_full_response_done", d => console.log("done:", d.final_text));
socket.on("error_response", d => console.warn("VelChat:", d.error));
socket.on("connect", () => socket.emit("chat_message",
  { prompt: "Say hello to the class in one sentence.", voice_mode: "af_heart", force_response_type: "text" }));
</script>
```

### 12.2 Browser audio output with WebCodecs

To play the returned Opus frames in a browser, decode them with WebCodecs and schedule the decoded buffers back-to-back.

Important browser constraint: browsers only start audio after a user click or tap. Create the `AudioContext` or call `resume()` from a click/tap handler. The page states WebCodecs works in Chrome, Edge, and the Quest browser. In a WebXR app, the sound plays through the headset.

```javascript
const audio = new AudioContext();
let playAt = 0, timestamp = 0;
const decoder = new AudioDecoder({
  output: data => {
    const buf = audio.createBuffer(1, data.numberOfFrames, data.sampleRate);
    data.copyTo(buf.getChannelData(0), { planeIndex: 0, format: "f32-planar" });
    data.close();
    const src = audio.createBufferSource();
    src.buffer = buf; src.connect(audio.destination);
    playAt = Math.max(playAt, audio.currentTime + 0.05);   // gapless: each frame starts where the last one ends
    src.start(playAt); playAt += buf.duration;
  },
  error: e => console.error(e),
});
decoder.configure({ codec: "opus", sampleRate: 24000, numberOfChannels: 1 });
socket.on("audio_frame", d => {
  decoder.decode(new EncodedAudioChunk({ type: "key", timestamp, data: d.frame }));
  timestamp += 20000;                                      // microseconds: 20 ms per frame
});
```

The example assumes the `socket` connection has already been created. Production code should create/resume the audio context from a user gesture and handle decoder lifecycle/errors.

## 13. Website interactive demo

The VelChat page contains a browser-based example client implemented in roughly 100 lines of JavaScript. It demonstrates:

- A configurable persona/system prompt for new conversations.
- Text input and a **Send** button.
- Voice selection.
- A **Hold to talk** button for speech input.
- Starting a **New conversation**.
- Live connection status (the captured page showed `Connected.`).

The sample persona prompt is:

> You are Sam, a friendly virtual person in a VR class at the University of Georgia. Answer in one or two short spoken sentences. No lists, no markdown, no emoji.

The demo's voice picker includes all voices listed in [Voice catalog](#6-voice-catalog), plus **No voice (text only)**.

## 14. Operational rules, privacy, and troubleshooting

### 14.1 Shared service etiquette

- The entire lab and the class share the GPUs.
- Send one request at a time and wait for `ai_full_response_done` before sending another.
- Do not put request emissions in Unity's `Update()` loop.

### 14.2 Privacy

- Everything sent to VelChat goes to UGA's AI service or lab machines.
- Do not send private information.
- Generated images and models can be accessed by anyone who has their URL.

### 14.3 Troubleshooting

- If every request fails (the page gives “cannot process audio” as an example), the problem is probably the server rather than the client code.
- Check for `error_response` and inspect its `error` field.
- If all requests continue to fail, report the issue in the class Discord.
- For Quest builds, verify the Android Internet permission / Unity **Internet Access: Require** setting.
- For browser audio playback, ensure an `AudioContext` is created or resumed as a result of a user gesture.
- For speech recognition, verify 16 kHz mono Opus encoding, 40 ms packets, base64 packet strings, and a recording duration of at least 0.5 seconds.

## 15. Integration decision guide for an AI coding agent

| Desired behavior | Recommended mechanism | Important details |
|---|---|---|
| Ordinary NPC conversation | `chat_message` with `force_response_type: "text"` | Use a stable `context_id` and persona prompt for a persistent character. |
| Speech output | Set `voice_mode` to a voice ID | Decode `audio_frame` as 24 kHz mono Opus, 20 ms frames. |
| Text-only response | Set `voice_mode: ""` | Still consume text events and wait for `ai_full_response_done`. |
| User push-to-talk | Send `opusAudioPackets` | 16 kHz mono Opus, 40 ms packets; collect at least 0.5 seconds. |
| Voice command transcription only | Audio + `transcribe_only: true` | Read `transcription_response.text`. |
| NPC/game action selection | `command_mode: true` | No history or speech; parse and validate returned JSON. |
| Image generation | `force_response_type: "image"` | Read `image_response.image_url`; prepend service base URL. |
| 3D asset generation | `force_response_type: "model"` | Read `model_response.model_url`; result is textured GLB; use glTFast in Unity. |
| Image understanding | `images` plus a question in `prompt` | Base64 JPEG/PNG, no `data:` prefix; resize to about 1,000 pixels. |
| Multiple independent characters | Separate `context_id` values | Same Socket.IO connection can service multiple contexts; events are tagged with context IDs. |

## 16. Source and related references

- VelChat documentation and interactive demo: <https://course-site.invalid/velchat/>
- Main CSCI 4830/6830 course site: <https://course-site.invalid/>
- SocketIOUnity package: <https://github.com/itisnajim/SocketIOUnity.git>
- VEL npm registry: <https://vel-registry.invalid>
- Full virtual-person client example: <https://github.com/ugavrclass2026/MultiInteractionExample2026/blob/main/Assets/VirtualPerson/Scripts/VelChatClient.cs>
- Socket.IO browser client 4.7.5: <https://cdn.jsdelivr.net/npm/socket.io-client@4.7.5/dist/socket.io.min.js>

---

## 17. Reference limitations

This Markdown file is based on the saved VelChat page at the source URL above. It documents the behavior, fields, event names, examples, package instructions, and operational rules shown on that page. The page does **not** specify a formal complete JSON Schema for every event, authentication model beyond “none needed,” rate limits, request timeouts, retry policy, or detailed acknowledgement payloads for `reset_context` and `delete_context`. Do not invent those details; consult the live documentation or course staff when they are required.
