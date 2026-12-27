# 31-ollama-vulkan-server.ps1 - loopback-only Ollama server for the minimal RAG.
# Uses Vulkan (27/29 layers on RTX 3050) instead of CUDA, which fails on this host.
param(
    [int]$Port = 21434
)

$ErrorActionPreference = 'Stop'
$env:OLLAMA_HOST = "127.0.0.1:$Port"
$env:OLLAMA_VULKAN = '1'
$env:CUDA_VISIBLE_DEVICES = '-1'
$env:OLLAMA_FLASH_ATTENTION = '0'
$env:OLLAMA_KV_CACHE_TYPE = 'f16'
$env:OLLAMA_NO_CLOUD = '1'
$env:OLLAMA_NOPRUNE = '1'
$env:OLLAMA_MAX_LOADED_MODELS = '1'
$env:OLLAMA_NUM_PARALLEL = '1'
$env:OLLAMA_CONTEXT_LENGTH = '4096'

$ollama = (Get-Command 'ollama' -ErrorAction Stop).Source
& $ollama serve
