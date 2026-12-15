<#
  Пересчитывает sha256 всех модов из папки mods\ и обновляет index.json.
  Новые файлы mods\*.cs автоматически добавляются в каталог (потом поправь name/author/description руками).

  Запуск (из папки, где лежит index.json):   powershell -ExecutionPolicy Bypass -File .\build-index.ps1
#>
$ErrorActionPreference = 'Stop'
$root      = $PSScriptRoot
$indexPath = Join-Path $root 'index.json'
$modsDir   = Join-Path $root 'mods'

$mods = @()
if (Test-Path $indexPath) {
    $existing = Get-Content $indexPath -Raw -Encoding UTF8 | ConvertFrom-Json
    if ($existing.mods) { $mods = @($existing.mods) }
}

foreach ($file in Get-ChildItem $modsDir -Filter *.cs) {
    $hash = (Get-FileHash $file.FullName -Algorithm SHA256).Hash.ToLower()
    $rel  = "mods/$($file.Name)"
    $entry = $mods | Where-Object { $_.url -eq $rel -or $_.url -like "*/$($file.Name)" } | Select-Object -First 1

    if ($entry) {
        $entry | Add-Member -NotePropertyName sha256 -NotePropertyValue $hash -Force
        Write-Host "обновлён  $($file.Name)  $hash"
    } else {
        $id = [IO.Path]::GetFileNameWithoutExtension($file.Name)
        $mods += [pscustomobject]@{
            id = $id; name = $id; author = ''; description = ''; icon = '🧩'
            version = '1.0.0'; url = $rel; sha256 = $hash; tags = @()
        }
        Write-Host "добавлен  $($file.Name)  $hash"
    }
}

$json = [pscustomobject]@{ mods = $mods } | ConvertTo-Json -Depth 6
[IO.File]::WriteAllText($indexPath, $json, (New-Object Text.UTF8Encoding($false)))   # UTF-8 без BOM
Write-Host "Готово: $indexPath"
