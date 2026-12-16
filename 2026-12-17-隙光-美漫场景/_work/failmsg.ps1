$f = Get-ChildItem 'C:/Codes/roguelike-game/.worktrees/feat-auto-20261217-fbe9cc90' -Recurse -Filter 'comic-world-tests-run2-results.xml' | Select-Object -First 1
$x = [xml](Get-Content $f.FullName -Raw)
foreach ($c in $x.SelectNodes("//test-case[@result='Failed']")) { $c.name; $c.failure.message.InnerText.Substring(0, [Math]::Min(400, $c.failure.message.InnerText.Length)); '----' }