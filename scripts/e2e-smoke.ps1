# E2E smoke + link crawl for Fincheck PME
# Usage: pwsh scripts/e2e-smoke.ps1 [-BaseUrl http://localhost:5188]
param(
    [string]$BaseUrl = 'http://localhost:5188'
)

$ErrorActionPreference = 'Continue'
$base = $BaseUrl.TrimEnd('/')
$cookieJar = Join-Path $env:TEMP ("fincheck-e2e-{0}.jar" -f [guid]::NewGuid().ToString('N'))
$fail = New-Object System.Collections.Generic.List[string]
$warn = New-Object System.Collections.Generic.List[string]
$ok = New-Object System.Collections.Generic.List[string]
$visited = New-Object 'System.Collections.Generic.HashSet[string]'

$pages = @(
    @{ Path = '/'; Expect = 'Fincheck|Dashboard|Entrar|app-sidebar' },
    @{ Path = '/dashboard'; Expect = 'Saldo|Runway|Dashboard|Cash|app-sidebar' },
    @{ Path = '/dashboard/executive'; Expect = 'Executivo|Burn|Saldo|Previs|app-sidebar' },
    @{ Path = '/banking/accounts'; Expect = 'Conta|Banco|IBAN|Ligar|app-sidebar' },
    @{ Path = '/banking/transactions'; Expect = 'Transa|Descri|app-sidebar' },
    @{ Path = '/banking/consents'; Expect = 'Consent|Banco|Liga|app-sidebar' },
    @{ Path = '/banking/import'; Expect = 'CSV|Import|app-sidebar' },
    @{ Path = '/banking/reconnect'; Expect = 'Reconnect|Banco|Ligar|app-sidebar|Demo' },
    @{ Path = '/banking/demo/reconnect'; Expect = 'Reconnect|Demo|Banco|app-sidebar' },
    @{ Path = '/cashflow'; Expect = 'Cash|Runway|Previs|app-sidebar' },
    @{ Path = '/categories'; Expect = 'Categoria|regra|app-sidebar' },
    @{ Path = '/invoices'; Expect = 'Fatura|Invoice|app-sidebar' },
    @{ Path = '/invoices/review'; Expect = 'Fatura|Revis|Aprovar|app-sidebar' },
    @{ Path = '/invoices/payable'; Expect = 'Pagar|Venc|Fatura|app-sidebar' },
    @{ Path = '/suppliers'; Expect = 'Fornecedor|NIF|app-sidebar' },
    @{ Path = '/insights'; Expect = 'Insight|Briefing|Negocia|app-sidebar' },
    @{ Path = '/insights/chat'; Expect = 'Chat|mensagem|Pergunt|app-sidebar' },
    @{ Path = '/alerts'; Expect = 'Alerta|notifica|app-sidebar' },
    @{ Path = '/reports'; Expect = 'Relat|Export|PDF|CSV|app-sidebar' },
    @{ Path = '/team'; Expect = 'Equipa|Membro|Convite|papel|Role|app-sidebar' },
    @{ Path = '/subscription'; Expect = 'Subscri|Plano|Starter|Growth|Pro|app-sidebar' },
    @{ Path = '/billing/demo/checkout'; Expect = 'Checkout|Plano|Subscri|Demo|app-sidebar' },
    @{ Path = '/settings'; Expect = 'Defini|RGPD|Privacidade|Export|app-sidebar' },
    @{ Path = '/settings/api-keys'; Expect = 'API|Key|Chave|app-sidebar' },
    @{ Path = '/settings/audit'; Expect = 'Audit|Acesso|Log|app-sidebar' },
    @{ Path = '/documents'; Expect = 'Documento|Ingest|Email|app-sidebar' },
    @{ Path = '/onboarding/tenant'; Expect = 'Tenant|Empresa|NIF|Onboard|app-sidebar' },
    @{ Path = '/admin/tenants'; Expect = 'Tenant|Admin|app-sidebar' },
    @{ Path = '/Account/Manage'; Expect = 'Profile|Manage|Email|Password|Conta' },
    @{ Path = '/Account/Manage/Email'; Expect = 'Email|Manage|Change' },
    @{ Path = '/Account/Manage/ChangePassword'; Expect = 'Password|palavra|Current|New' },
    @{ Path = '/Account/Manage/TwoFactorAuthentication'; Expect = 'Two-factor|2FA|Authenticator|authenticator' },
    @{ Path = '/Account/Manage/PersonalData'; Expect = 'Personal|Download|Delete|dados' }
)

function Get-StatusAndBody([string]$url, [string]$method = 'GET', [string]$body = $null, [string]$contentType = $null) {
    $outFile = Join-Path $env:TEMP ("e2e-body-{0}.html" -f [guid]::NewGuid().ToString('N'))
    $hdrFile = Join-Path $env:TEMP ("e2e-hdr-{0}.txt" -f [guid]::NewGuid().ToString('N'))
    $args = @('-s', '-D', $hdrFile, '-o', $outFile, '-c', $cookieJar, '-b', $cookieJar, '--max-redirs', '0')
    if ($method -ne 'GET') {
        $args += @('-X', $method)
    }
    if ($body) {
        $args += @('--data-binary', $body)
    }
    if ($contentType) {
        $args += @('-H', "Content-Type: $contentType")
    }
    $args += $url
    & curl.exe @args | Out-Null

    $statusLine = (Get-Content $hdrFile -ErrorAction SilentlyContinue | Where-Object { $_ -match '^HTTP/' } | Select-Object -Last 1)
    $code = 0
    if ($statusLine -match 'HTTP/\S+\s+(\d+)') { $code = [int]$Matches[1] }
    $location = $null
    $locLine = (Get-Content $hdrFile -ErrorAction SilentlyContinue | Where-Object { $_ -match '^Location:' } | Select-Object -Last 1)
    if ($locLine -match '^Location:\s*(.+)$') { $location = $Matches[1].Trim() }
    $html = ''
    if (Test-Path $outFile) { $html = Get-Content $outFile -Raw -ErrorAction SilentlyContinue }
    if (-not $html) { $html = '' }
    return [pscustomobject]@{ Code = $code; Location = $location; Html = $html; OutFile = $outFile; HdrFile = $hdrFile }
}

function Test-PageHealth([string]$path, [string]$html, [int]$code, [string]$expect) {
    $issues = New-Object System.Collections.Generic.List[string]
    if ($code -ge 400) { $issues.Add("http_$code") | Out-Null }
    if ($html -match '(?i)An unhandled exception occurred|SqlException|NullReferenceException|InvalidOperationException') {
        $issues.Add('unhandled_exception') | Out-Null
    }
    if ($html -match '(?i)A valid antiforgery token was not provided') {
        $issues.Add('antiforgery') | Out-Null
    }
    if ($html -match '(?i)sess\?o|confirma\?\?o|inv\?lidos|Inicie sess\?') {
        $issues.Add('mojibake_encoding') | Out-Null
    }
    # Visible Blazor error UI (display not none)
    if ($html -match 'id="blazor-error-ui"[^>]*style="[^"]*display:\s*block') {
        $issues.Add('blazor_error_ui') | Out-Null
    }
    $needsLogin = ($html -match '(?i)Inicie sess') -and ($html -notmatch 'app-sidebar') -and ($path -notmatch '^/Account/')
    if ($needsLogin) { $issues.Add('redirected_to_login') | Out-Null }
    if ($expect -and ($html -notmatch $expect)) { $issues.Add('missing_expected_content') | Out-Null }
    return $issues
}

function Get-InternalLinks([string]$html) {
    $links = New-Object System.Collections.Generic.List[string]
    foreach ($m in [regex]::Matches($html, 'href\s*=\s*"([^"]+)"', 'IgnoreCase')) {
        $href = $m.Groups[1].Value.Trim()
        if ([string]::IsNullOrWhiteSpace($href)) { continue }
        if ($href.StartsWith('#') -or $href.StartsWith('mailto:') -or $href.StartsWith('javascript:')) { continue }
        if ($href -match '^https?://' -and $href -notmatch [regex]::Escape(($base -replace '^https?://',''))) { continue }
        if ($href.StartsWith('http')) {
            try {
                $u = [uri]$href
                $path = $u.AbsolutePath
                if ($u.Query) { $path += '?' + $u.Query }
            } catch { continue }
        } else {
            if (-not $href.StartsWith('/')) { $href = '/' + $href.TrimStart('~') }
            $path = ($href -split '#')[0]
        }
        if ($path -match '^/_framework|^/lib/|^/css/|^/js/|^/favicon|^/manifest') { continue }
        if ($path -match '\.(css|js|map|png|jpg|svg|woff2?)$') { continue }
        if (-not $links.Contains($path)) { $links.Add($path) | Out-Null }
    }
    return $links
}

Write-Host "=== BASE $base ==="
Write-Host "=== LOGIN (PasswordLogin) ==="
$loginGet = Get-StatusAndBody "$base/Account/Login"
if ($loginGet.Code -ne 200) {
    $fail.Add("LOGIN_PAGE http=$($loginGet.Code)") | Out-Null
    Write-Host "FAIL login page $($loginGet.Code)"
} else {
    $ok.Add('login-page') | Out-Null
    Write-Host 'OK login page'
    if ($loginGet.Html -notmatch 'fc-login-loading') {
        $warn.Add('login loading overlay missing') | Out-Null
        Write-Host 'WARN login loading overlay missing'
    } else {
        $ok.Add('login-loading-ui') | Out-Null
    }
}

$loginPost = Get-StatusAndBody "$base/Account/PasswordLogin" 'POST' `
    'email=demo%40fincheck.local&password=Demo%2123456&returnUrl=dashboard' `
    'application/x-www-form-urlencoded'

Write-Host ("LOGIN POST -> {0} Location={1}" -f $loginPost.Code, $loginPost.Location)
if ($loginPost.Code -in 302,303 -and $loginPost.Location -match 'dashboard') {
    $ok.Add('login-redirect') | Out-Null
    Write-Host 'OK login redirect'
} else {
    $fail.Add("LOGIN_REDIRECT code=$($loginPost.Code) loc=$($loginPost.Location)") | Out-Null
    Write-Host 'FAIL login redirect'
}

$jarText = Get-Content $cookieJar -Raw -ErrorAction SilentlyContinue
if ($jarText -notmatch 'AspNetCore\.Identity\.Application') {
    $fail.Add('AUTH_COOKIE missing') | Out-Null
    Write-Host 'FAIL auth cookie missing'
} else {
    $ok.Add('auth-cookie') | Out-Null
    Write-Host 'OK auth cookie'
}

Write-Host "=== NAV + KNOWN PAGES ==="
foreach ($p in $pages) {
    $null = $visited.Add($p.Path)
    $res = Get-StatusAndBody "$base$($p.Path)"
    # follow one redirect manually for auth bounce
    if ($res.Code -in 301,302,303 -and $res.Location) {
        $loc = $res.Location
        if ($loc.StartsWith('http')) { $next = $loc } else { $next = "$base$loc" }
        $res = Get-StatusAndBody $next
    }
    $issues = Test-PageHealth $p.Path $res.Html $res.Code $p.Expect
    if ($issues.Count -eq 0) {
        Write-Host "OK $($p.Path)"
        $ok.Add($p.Path) | Out-Null
    } else {
        $msg = "FAIL($($res.Code)) $($p.Path) => $($issues -join ',')"
        Write-Host $msg
        $fail.Add($msg) | Out-Null
    }

    foreach ($link in (Get-InternalLinks $res.Html)) {
        if ($link -match '^/Account/Logout') { continue }
        if (-not $visited.Contains($link) -and $link.StartsWith('/')) {
            # queue extra crawl below
        }
    }
}

Write-Host "=== LINK CRAWL (from dashboard nav) ==="
$dash = Get-StatusAndBody "$base/dashboard"
$extra = Get-InternalLinks $dash.Html
foreach ($link in $extra) {
    if ($visited.Contains($link)) { continue }
    if ($link -match '^/Account/Logout|^/Account/PasswordLogin') { continue }
    $null = $visited.Add($link)
    $res = Get-StatusAndBody "$base$link"
    if ($res.Code -in 301,302,303 -and $res.Location) {
        $loc = $res.Location
        if ($loc.StartsWith('http')) { $next = $loc } else { $next = "$base$loc" }
        # Auth challenge to login is a fail for in-app links
        if ($loc -match 'Account/Login') {
            $msg = "FAIL_LINK($($res.Code)) $link => auth_challenge"
            Write-Host $msg
            $fail.Add($msg) | Out-Null
            continue
        }
        $res = Get-StatusAndBody $next
    }
    $issues = Test-PageHealth $link $res.Html $res.Code $null
    # For unknown pages, only hard-fail on crashes / 5xx / antiforgery / login bounce
    $hard = $issues | Where-Object { $_ -in @('unhandled_exception','antiforgery','redirected_to_login','blazor_error_ui') -or $_ -like 'http_5*' -or $_ -eq 'http_400' }
    if ($hard.Count -eq 0 -and $res.Code -lt 400) {
        Write-Host "OK_LINK $link"
        $ok.Add("link:$link") | Out-Null
    } elseif ($res.Code -eq 404) {
        $msg = "WARN_LINK 404 $link"
        Write-Host $msg
        $warn.Add($msg) | Out-Null
    } else {
        $msg = "FAIL_LINK($($res.Code)) $link => $($issues -join ',')"
        Write-Host $msg
        $fail.Add($msg) | Out-Null
    }
}

Write-Host "=== API ==="
$api = Get-StatusAndBody "$base/api/reports/transactions.csv"
if ($api.Code -eq 200 -and $api.Html -match 'Amount|Description|Currency|,') {
    Write-Host 'OK /api/reports/transactions.csv'
    $ok.Add('/api/reports/transactions.csv') | Out-Null
} else {
    $msg = "FAIL API csv status=$($api.Code)"
    Write-Host $msg
    $fail.Add($msg) | Out-Null
}

$apiHealth = Get-StatusAndBody "$base/api/health"
if ($apiHealth.Code -in 200,404) {
    if ($apiHealth.Code -eq 200) { $ok.Add('/api/health') | Out-Null; Write-Host 'OK /api/health' }
    else { $warn.Add('no /api/health endpoint') | Out-Null; Write-Host 'WARN no /api/health' }
}

Write-Host "=== LOGOUT ==="
$logout = Get-StatusAndBody "$base/Account/Logout" 'POST' 'returnUrl=' 'application/x-www-form-urlencoded'
Write-Host ("LOGOUT -> {0} Location={1}" -f $logout.Code, $logout.Location)
if ($logout.Code -in 302,303) {
    $ok.Add('logout') | Out-Null
    Write-Host 'OK logout'
} else {
    $fail.Add("LOGOUT code=$($logout.Code) body_has_af=$($logout.Html -match 'antiforgery')") | Out-Null
    Write-Host 'FAIL logout'
}

$after = Get-StatusAndBody "$base/dashboard"
if ($after.Code -in 301,302,303 -and $after.Location -match 'Login') {
    $ok.Add('logout-session-cleared') | Out-Null
    Write-Host 'OK session cleared (dashboard challenges login)'
} elseif ($after.Html -match '(?i)Inicie sess' -and $after.Html -notmatch 'app-sidebar') {
    $ok.Add('logout-session-cleared') | Out-Null
    Write-Host 'OK session cleared'
} else {
    $warn.Add('logout may not clear session (dashboard still reachable)') | Out-Null
    Write-Host 'WARN dashboard still reachable after logout'
}

Write-Host ''
Write-Host '=== SUMMARY ==='
Write-Host ("OK:   {0}" -f $ok.Count)
Write-Host ("WARN: {0}" -f $warn.Count)
Write-Host ("FAIL: {0}" -f $fail.Count)
if ($warn.Count -gt 0) {
    Write-Host 'Warnings:'
    $warn | ForEach-Object { Write-Host " - $_" }
}
if ($fail.Count -gt 0) {
    Write-Host 'Failures:'
    $fail | ForEach-Object { Write-Host " - $_" }
    exit 1
}
Write-Host 'All E2E checks passed'
exit 0
