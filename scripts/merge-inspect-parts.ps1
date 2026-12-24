$ErrorActionPreference = 'Stop'

# Merges all part-*.md files (worker parts and the split pass) into one markdown
# ordered by page number. Pages that are still missing are reported.

$WorkDir = "$env:TEMP\pdfinsight-inspect"
$totalPages = 525

$pages = @{}
foreach ($part in Get-ChildItem -Path $WorkDir -Filter 'part-*.md') {
  $text = Get-Content $part.FullName -Raw
  $headers = [regex]::Matches($text, '(?m)^## Page (\d+)\r?$')
  for ($i = 0; $i -lt $headers.Count; $i++) {
    $number = [int]$headers[$i].Groups[1].Value
    $start = $headers[$i].Index + $headers[$i].Length
    $length = if ($i + 1 -lt $headers.Count) { $headers[$i + 1].Index - $start } else { $text.Length - $start }
    $pages[$number] = $text.Substring($start, $length).Trim()
  }
}

$merged = "$WorkDir\full-inspect.md"
$builder = [System.Text.StringBuilder]::new()
foreach ($number in 1..$totalPages) {
  if ($pages.ContainsKey($number)) {
    [void]$builder.AppendLine("## Page $number")
    [void]$builder.AppendLine($pages[$number])
    [void]$builder.AppendLine()
  }
}
Set-Content -Path $merged -Value $builder.ToString() -Encoding UTF8

$missing = 1..$totalPages | Where-Object { -not $pages.ContainsKey($_) }
"merged $($pages.Count) of $totalPages pages into $merged"
if ($missing) { "missing pages: " + ($missing -join ', ') }