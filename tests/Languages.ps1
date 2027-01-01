# Check app dictionaries, placeholders and references without opening audio devices.
$ErrorActionPreference = 'Stop'
Push-Location "$PSScriptRoot/.."
try {
    $codes = 'en','de','es','fr','pt-BR','uk','ja','ko','zh-CN'
    $available = @{}
    foreach ($file in Get-ChildItem VoxLane/Languages/*.json) {
        $dictionary = Get-Content $file.FullName -Raw | ConvertFrom-Json -AsHashtable
        foreach ($key in $dictionary.Keys) {
            $available[$key] = $true
            $expected = [regex]::Matches($key,'\{\d+[^}]*\}').Value | Sort-Object
            foreach ($code in $codes) {
                $text = $dictionary[$key][$code]
                if ([string]::IsNullOrWhiteSpace($text)) {throw "$key is missing in $code"}
                $actual = [regex]::Matches($text,'\{\d+[^}]*\}').Value | Sort-Object
                if (($actual -join ',') -cne ($expected -join ',')) {throw "Format mismatch $key / $code"}
            }
        }
    }
    foreach ($source in Get-ChildItem VoxLane/*.cs) {
        foreach ($m in [regex]::Matches((Get-Content $source -Raw),'L\.[TF]\("((?:[^"\\]|\\.)*)"')) {
            $key=[regex]::Unescape($m.Groups[1].Value)
            if (!$available.ContainsKey($key)) { throw "Missing translation for $key in $source" }
        }
    }
    $base = ([xml](Get-Content Android/res/values/strings.xml -Raw)).resources.string.name
    foreach ($folder in Get-ChildItem Android/res/values* -Directory) {
        $labels = ([xml](Get-Content "$($folder.FullName)/strings.xml" -Raw)).resources.string
        if ((Compare-Object $base $labels.name) -or ($labels | Where-Object { !$_.InnerText.Trim() })) {
            throw "Check resources in $folder"
        }
    }
    if ((Get-ChildItem Android/res/values* -Directory).Count -ne 10) { throw 'Expected ten Android locales.' }
    "Verified 10 languages, $($available.Count) Windows messages and $($base.Count) Android resources."
} finally { Pop-Location }
