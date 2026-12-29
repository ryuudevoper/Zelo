# Junta os PNG de tools/icone em src/Zelo/Assets/zelo.ico e copia o maior para docs/imagens/zelo.png (usado no README).
# Os PNG saem de tools/estrela.py, um desenho por tamanho.
$png = Get-ChildItem "$PSScriptRoot\icone\icone-*.png" | Sort-Object { [int]($_.BaseName -replace '\D') }
$bw = New-Object IO.BinaryWriter ([IO.File]::Create("$PSScriptRoot\..\src\Zelo\Assets\zelo.ico"))
$bw.Write([UInt16]0); $bw.Write([UInt16]1); $bw.Write([UInt16]$png.Count)
$offset = 6 + 16 * $png.Count
foreach ($f in $png) {
    $n = [int]($f.BaseName -replace '\D'); $lado = [byte]($n % 256) # 256 vira 0, como o formato pede
    $bw.Write($lado); $bw.Write($lado); $bw.Write([UInt16]0); $bw.Write([UInt16]1); $bw.Write([UInt16]32)
    $bw.Write([UInt32]$f.Length); $bw.Write([UInt32]$offset); $offset += $f.Length
}
foreach ($f in $png) { $bw.Write([IO.File]::ReadAllBytes($f.FullName)) }
$bw.Close()
Copy-Item $png[-1].FullName "$PSScriptRoot\..\docs\imagens\zelo.png"
