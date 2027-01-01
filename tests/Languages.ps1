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
    # Qualifier-only folders such as values-night may provide colors without a locale.
    $locales = @(Get-ChildItem Android/res/values* -Directory | Where-Object { Test-Path "$($_.FullName)/strings.xml" })
    foreach ($folder in $locales) {
        $labels = ([xml](Get-Content "$($folder.FullName)/strings.xml" -Raw)).resources.string
        if ((Compare-Object $base $labels.name) -or ($labels | Where-Object { !$_.InnerText.Trim() })) {
            throw "Check resources in $folder"
        }
    }
    if ($locales.Count -ne 10) { throw 'Expected ten Android locales.' }
    $day = ([xml](Get-Content Android/res/values/colors.xml -Raw)).resources.color.name
    $night = ([xml](Get-Content Android/res/values-night/colors.xml -Raw)).resources.color.name
    if (Compare-Object $day $night) { throw 'Android palettes must define the same colors.' }
    "Verified 10 languages, $($available.Count) Windows messages and $($base.Count) Android resources."
} finally { Pop-Location }
