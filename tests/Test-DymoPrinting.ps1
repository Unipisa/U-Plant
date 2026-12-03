param([string]$BrowserPath = 'C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe')
$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path $PSScriptRoot -Parent
$temporaryRoot = Join-Path ([IO.Path]::GetTempPath()) ('uplant-dymo-check-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $temporaryRoot | Out-Null
$partial = Get-Content -Raw (Join-Path $repoRoot 'UPlant\Views\Shared\_DymoLabelPrinting.cshtml')
$feedback = Get-Content -Raw (Join-Path $repoRoot 'UPlant\Views\Shared\_DymoPrintFeedback.cshtml')
$partial = [regex]::Replace($partial, '^@\{[\s\S]*?\}\s*', '')
$partial = [regex]::Replace($partial, '@if\s*\(printing\.BluetoothOnWindows\)\s*\{[^}]*\}', '')
$partial = $partial.Replace('data-show-dialog="@(printing.ShowDialog ? "true" : "false")" data-printer-name="@printing.PrinterName"', '')
$partial = $partial.Replace('data-legacy-template-url="@Url.Content("~/labels/individual-450-11352.xml")"', 'data-legacy-template-url="legacy-template"')
$partial = [regex]::Replace($partial, '<script[\s\S]*?</script>', '')
$partial = $partial.Replace('data-template-url="@Url.Content("~/labels/individual-640cb-24mm.xml")"', 'data-template-url="test-template"')
$templateJson = ConvertTo-Json -Compress -InputObject (Get-Content -Raw (Join-Path $repoRoot 'UPlant\wwwroot\labels\individual-640cb-24mm.xml'))
$legacyTemplateJson = ConvertTo-Json -Compress -InputObject (Get-Content -Raw (Join-Path $repoRoot 'UPlant\wwwroot\labels\individual-450-11352.xml'))
$vendorUrl = ([uri](Join-Path $repoRoot 'UPlant\wwwroot\js\dymo.connect.framework.js')).AbsoluteUri
$moduleUrl = ([uri](Join-Path $repoRoot 'UPlant\wwwroot\js\uplant-dymo.js')).AbsoluteUri
$testUrl = ([uri](Join-Path $PSScriptRoot 'dymo-printing.browser.js')).AbsoluteUri
$html = @"
<!doctype html><html><meta charset="utf-8"><body>$feedback$partial<pre id="test-results">RUNNING</pre>
<script src="$vendorUrl"></script>
<script>
window.testTemplate = $templateJson;
window.testLegacyTemplate = $legacyTemplateJson;
window.testPrintCalls = [];
window.testModalCalls = [];
window.testRenderCalls = 0;
window.testPrinters = [
    { name: '450 Turbo', modelName: '450', printerType: 'LabelWriterPrinter', isConnected: true },
    { name: '640CB offline', modelName: '640', printerType: 'TapePrinter', isConnected: false },
    { name: '640CB USB', modelName: 'DYMO LabelManager Executive 640', printerType: 'TapePrinter', isConnected: true, isAutoCutSupported: true }
];
window.jQuery = function () { return { modal: function (action) { window.testModalCalls.push(action); }, on: function () {} }; };
window.fetch = async function (url) { return { ok: true, text: async function () { return url.includes('legacy-template') ? window.testLegacyTemplate : window.testTemplate; } }; };
const sdk = window.dymo.label.framework;
sdk.init = function (callback) { callback(); };
sdk.getPrintersAsync = async function () { return window.testPrinters; };
const openXml = sdk.openLabelXml;
sdk.openLabelXml = function (xml) {
    const label = openXml(xml);
    label.renderAsync = async function () { window.testRenderCalls++; window.testLastRenderedXml = label.getLabelXml(); return 'iVBORw0KGgo='; };
    label.printAsync = async function (printer, params) {
        window.testPrintCalls.push({ printer, params, xml: label.getLabelXml() });
        if (window.testPrintFailure) throw new Error('Simulated service failure');
    };
    return label;
};
</script>
<script src="$moduleUrl"></script><script src="$testUrl"></script></body></html>
"@
$htmlPath = Join-Path $temporaryRoot 'check.html'
[IO.File]::WriteAllText($htmlPath, $html)
$browserArguments = @('--headless=new', '--disable-gpu', '--no-first-run', '--no-default-browser-check',
    ('"--user-data-dir=' + (Join-Path $temporaryRoot 'profile') + '"'), '--dump-dom', '--virtual-time-budget=5000', ([uri]$htmlPath).AbsoluteUri)
$outputPath = Join-Path $temporaryRoot 'stdout.txt'
$process = Start-Process -FilePath $BrowserPath -ArgumentList $browserArguments -WindowStyle Hidden -PassThru -Wait `
    -RedirectStandardOutput $outputPath -RedirectStandardError (Join-Path $temporaryRoot 'stderr.txt')
$browserOutput = Get-Content -Raw $outputPath
$result = [regex]::Match($browserOutput, '<pre id="test-results">([^<]+)</pre>').Groups[1].Value
if ($result -notmatch '^PASS ') { throw "DYMO browser checks: $result (diagnostics: $htmlPath)" }
Write-Output $result
