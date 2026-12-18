# Running Ollama qwen2.5:7b on a RunPod GPU
Running LLM workload in the cloud on [RunPod](https://www.runpod.io)

This guide sets up [Ollama](https://ollama.com) on a rented GPU and connects it to your own computer through an SSH tunnel. Your programs then use the cloud GPU as if Ollama were running locally, at `http://localhost:11435`. Nothing is opened to the internet. The commands are for Windows PowerShell; on macOS and Linux they're the same, except `type` is `cat`.

```
Local computer  →  localhost:11435  →  SSH tunnel  →  Pod: Ollama on port 11434
```

## 1. SSH key (once)

RunPod logs you in with an SSH key, not a password.

1. Check if you have a key, in PowerShell:
   ```
   type $HOME\.ssh\id_xx00000.pub
   ```
   It prints one line starting with `ssh-xx00000`. If the file doesn't exist, make a key:
   ```
   ssh-keygen -t xx00000
   ```
   Press Enter at every question.
2. Copy that line and add it in RunPod: **Settings → SSH Public Keys**. Pods started after this get the key.

Only the `.pub` file is shared. Never share `id_xx00000` (without `.pub`): that's your private key.

## 2. Start a Pod

1. RunPod → **Pods → Deploy**. Pick a GPU with 24 GB (e.g. RTX 3090 or 4090) and a PyTorch or Ubuntu template.
2. When it's running, open **Connect** on the Pod. Note the **SSH over exposed TCP** line, for example:
   ```
   ssh root@000.000.0.00 -p 40194 -i ~/.ssh/id_xx00000
   ```
   The IP and port (here `000.000.0.00` and `40194`) change each time the Pod starts. Use yours in the commands below.

## 3. Connect and set up Ollama (once per Pod)

```
ssh root@<IP> -p <PORT> -i ~/.ssh/id_xx00000
```

The first time it asks whether to trust the server: type `yes`.

**It asks for a password?** The Pod doesn't have your key. Log in with the other address from the Connect panel (`ssh <id>@ssh.runpod.io -i ~/.ssh/id_xx00000`) or RunPod's web terminal, and add the key by hand:

```
mkdir -p ~/.ssh && echo "<your ssh-xx00000 line>" >> ~/.ssh/authorized_keys && chmod 700 ~/.ssh && chmod 600 ~/.ssh/authorized_keys
```

On the Pod, install Ollama, start it and download the model (any model from [ollama.com/library](https://ollama.com/library) works):

```
curl -fsSL https://ollama.com/install.sh | sh
OLLAMA_NUM_PARALLEL=8 nohup ollama serve > ollama.log 2>&1 &
ollama pull qwen2.5:7b
```

`OLLAMA_NUM_PARALLEL=8` lets the GPU answer 8 requests at once. Use 1 if only one program asks one question at a time. `nohup … &` keeps Ollama running after you log out.

Check the GPU with `nvidia-smi`. Restart Ollama with:

```
pkill ollama
OLLAMA_NUM_PARALLEL=8 nohup ollama serve > ollama.log 2>&1 &
```

## 4. Open the tunnel (every session)

In a PowerShell window:

```
ssh -N -L 11435:localhost:11434 root@<IP> -p <PORT> -i ~/.ssh/id_xx00000
```

It shows nothing and seems to hang: that's correct, the tunnel is open.

**Keep this window open while you use the Pod.** Closing it cuts the connection.

Port `11435` is used on your computer so it doesn't clash with a local Ollama on the default `11434`. Any free port works.

## 5. Test

In a second PowerShell window:

```
curl http://localhost:11435
```

It should say `Ollama is running`. (PowerShell may show a security warning first; answer `y`.)

Ask the model something:

```
curl http://localhost:11435/api/generate -Method Post -Body '{"model":"qwen2.5:7b","prompt":"Say hello","stream":false}'
```

## 6. Use it from your programs

Point any Ollama client at `http://localhost:11435` instead of the default `http://localhost:11434`:

- **Ollama's command line:** set `OLLAMA_HOST` first.
  ```
  $env:OLLAMA_HOST = "http://localhost:11435"
  ollama run qwen2.5:7b
  ```
- **Code and apps:** use `http://localhost:11435` as the server URL (Ollama API: `/api/chat`, `/api/generate`), or `http://localhost:11435/v1` for apps that expect an OpenAI-compatible API.

## 7. When done

**Stop the Pod** in RunPod. It's charged by the hour while it runs, even when idle.

Next time: start the Pod, note the new IP and port, start Ollama (step 3, if the Pod was reset), open the tunnel (step 4) and test (step 5).

## Windows to keep open

| Window | Command | Keep open? |
| --- | --- | --- |
| Tunnel | `ssh -N -L 11435:localhost:11434 root@<IP> -p <PORT> -i ~/.ssh/id_xx00000` | **Yes**, while you use the Pod |
| Pod session | `ssh root@<IP> -p <PORT> -i ~/.ssh/id_xx00000` | No. Ollama keeps running after you close it |
| Test | `curl http://localhost:11435` | No |
