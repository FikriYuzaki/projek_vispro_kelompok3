[CmdletBinding()]
param()

$ErrorActionPreference = "Stop"

Add-Type -AssemblyName System.Net.Http
Add-Type -AssemblyName System.Web.Extensions

$jsonSerializer = New-Object System.Web.Script.Serialization.JavaScriptSerializer

function Require-Env {
    param([Parameter(Mandatory = $true)][string]$Name)
    $value = [Environment]::GetEnvironmentVariable($Name)
    if ([string]::IsNullOrWhiteSpace($value)) {
        throw "Missing required environment variable: $Name"
    }
    return $value.Trim()
}

function Parse-JsonSafe {
    param([string]$Raw)
    if ([string]::IsNullOrWhiteSpace($Raw)) {
        return $null
    }
    return $jsonSerializer.DeserializeObject($Raw)
}

function Invoke-Api {
    param(
        [Parameter(Mandatory = $true)][System.Net.Http.HttpClient]$Client,
        [Parameter(Mandatory = $true)][string]$Method,
        [Parameter(Mandatory = $true)][string]$Url,
        [Parameter(Mandatory = $true)][string]$AnonKey,
        [string]$BearerToken = "",
        [object]$Body = $null,
        [byte[]]$RawBytes = $null,
        [string]$ContentType = "application/json",
        [string]$Prefer = ""
    )

    $request = New-Object System.Net.Http.HttpRequestMessage([System.Net.Http.HttpMethod]::new($Method), $Url)
    $request.Headers.Add("apikey", $AnonKey)
    if (-not [string]::IsNullOrWhiteSpace($BearerToken)) {
        $request.Headers.Authorization = New-Object System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", $BearerToken)
    }
    if (-not [string]::IsNullOrWhiteSpace($Prefer)) {
        $request.Headers.Add("Prefer", $Prefer)
    }

    if ($null -ne $RawBytes) {
        $content = New-Object System.Net.Http.ByteArrayContent(,$RawBytes)
        $content.Headers.ContentType = [System.Net.Http.Headers.MediaTypeHeaderValue]::Parse($ContentType)
        $request.Content = $content
    } elseif ($null -ne $Body) {
        $json = $jsonSerializer.Serialize($Body)
        $request.Content = New-Object System.Net.Http.StringContent($json, [System.Text.Encoding]::UTF8, $ContentType)
    }

    $response = $Client.SendAsync($request).GetAwaiter().GetResult()
    $rawBody = $response.Content.ReadAsStringAsync().GetAwaiter().GetResult()
    return [pscustomobject]@{
        StatusCode = [int]$response.StatusCode
        RawBody    = $rawBody
        Data       = Parse-JsonSafe -Raw $rawBody
    }
}

function Sign-In {
    param(
        [System.Net.Http.HttpClient]$Client,
        [string]$BaseUrl,
        [string]$AnonKey,
        [string]$Email,
        [string]$Password
    )

    $res = Invoke-Api -Client $Client -Method "POST" -Url "$BaseUrl/auth/v1/token?grant_type=password" -AnonKey $AnonKey -Body @{
        email    = $Email
        password = $Password
    }
    if ($res.StatusCode -lt 200 -or $res.StatusCode -ge 300 -or $null -eq $res.Data -or -not $res.Data.ContainsKey("access_token")) {
        throw "Login failed for account (HTTP $($res.StatusCode))."
    }
    return [pscustomobject]@{
        AccessToken = [string]$res.Data["access_token"]
        UserId      = [string]$res.Data["user"]["id"]
    }
}

$script:Failures = 0
function Assert-Check {
    param(
        [string]$Name,
        [bool]$Condition,
        [string]$Detail = ""
    )
    if ($Condition) {
        Write-Host "[PASS] $Name"
    } else {
        $script:Failures++
        Write-Host "[FAIL] $Name ($Detail)"
    }
}

$baseUrl = (Require-Env "CUPPACLUB_SUPABASE_URL").TrimEnd('/')
$anonKey = Require-Env "CUPPACLUB_SUPABASE_ANON_KEY"
$adminEmail = Require-Env "TEST_ADMIN_EMAIL"
$adminPassword = Require-Env "TEST_ADMIN_PASSWORD"
$staffEmail = Require-Env "TEST_STAFF_EMAIL"
$staffPassword = Require-Env "TEST_STAFF_PASSWORD"
$custEmail = Require-Env "TEST_CUSTOMER_EMAIL"
$custPassword = Require-Env "TEST_CUSTOMER_PASSWORD"
$targetCustomerId = [Environment]::GetEnvironmentVariable("TEST_TARGET_CUSTOMER_ID")

$httpClient = New-Object System.Net.Http.HttpClient
$httpClient.Timeout = [TimeSpan]::FromSeconds(15)

$createdMenuItemId = $null
$uploadedPhotoPath = "verify-role-test-$([Guid]::NewGuid().ToString('N').Substring(0, 8)).png"
$adminSession = $null
$tinyPngBytes = [Convert]::FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO7+X2QAAAAASUVORK5CYII=")

try {
    $adminSession = Sign-In -Client $httpClient -BaseUrl $baseUrl -AnonKey $anonKey -Email $adminEmail -Password $adminPassword
    $staffSession = Sign-In -Client $httpClient -BaseUrl $baseUrl -AnonKey $anonKey -Email $staffEmail -Password $staffPassword
    $custSession = Sign-In -Client $httpClient -BaseUrl $baseUrl -AnonKey $anonKey -Email $custEmail -Password $custPassword

    # 1. Role RPC helpers
    $adminIsAdmin = Invoke-Api -Client $httpClient -Method "POST" -Url "$baseUrl/rest/v1/rpc/is_admin" -AnonKey $anonKey -BearerToken $adminSession.AccessToken -Body @{}
    $adminIsStaff = Invoke-Api -Client $httpClient -Method "POST" -Url "$baseUrl/rest/v1/rpc/is_staff" -AnonKey $anonKey -BearerToken $adminSession.AccessToken -Body @{}
    Assert-Check "Admin is_admin() = true" ($adminIsAdmin.StatusCode -eq 200 -and $adminIsAdmin.Data -eq $true) "HTTP $($adminIsAdmin.StatusCode)"
    Assert-Check "Admin is_staff() = true" ($adminIsStaff.StatusCode -eq 200 -and $adminIsStaff.Data -eq $true) "HTTP $($adminIsStaff.StatusCode)"

    $staffIsAdmin = Invoke-Api -Client $httpClient -Method "POST" -Url "$baseUrl/rest/v1/rpc/is_admin" -AnonKey $anonKey -BearerToken $staffSession.AccessToken -Body @{}
    $staffIsStaff = Invoke-Api -Client $httpClient -Method "POST" -Url "$baseUrl/rest/v1/rpc/is_staff" -AnonKey $anonKey -BearerToken $staffSession.AccessToken -Body @{}
    Assert-Check "Staff is_admin() = false" ($staffIsAdmin.StatusCode -eq 200 -and $staffIsAdmin.Data -eq $false) "HTTP $($staffIsAdmin.StatusCode)"
    Assert-Check "Staff is_staff() = true" ($staffIsStaff.StatusCode -eq 200 -and $staffIsStaff.Data -eq $true) "HTTP $($staffIsStaff.StatusCode)"

    $custIsAdmin = Invoke-Api -Client $httpClient -Method "POST" -Url "$baseUrl/rest/v1/rpc/is_admin" -AnonKey $anonKey -BearerToken $custSession.AccessToken -Body @{}
    $custIsStaff = Invoke-Api -Client $httpClient -Method "POST" -Url "$baseUrl/rest/v1/rpc/is_staff" -AnonKey $anonKey -BearerToken $custSession.AccessToken -Body @{}
    Assert-Check "Customer is_admin() = false" ($custIsAdmin.StatusCode -eq 200 -and $custIsAdmin.Data -eq $false) "HTTP $($custIsAdmin.StatusCode)"
    Assert-Check "Customer is_staff() = false" ($custIsStaff.StatusCode -eq 200 -and $custIsStaff.Data -eq $false) "HTTP $($custIsStaff.StatusCode)"

    # 2. Admin catalog & photo write verification (cleaned up in finally)
    $slug = "verify-role-" + [Guid]::NewGuid().ToString("N").Substring(0, 8)
    $insertMenu = Invoke-Api -Client $httpClient -Method "POST" -Url "$baseUrl/rest/v1/menu_items" -AnonKey $anonKey -BearerToken $adminSession.AccessToken -Prefer "return=representation" -Body @{
        name         = "Verify Role Test Drink"
        slug         = $slug
        category     = "Coffee"
        description  = "Temporary role verification record"
        base_price   = 25000
        is_available = $false
    }
    if ($insertMenu.StatusCode -ge 200 -and $insertMenu.StatusCode -lt 300 -and $insertMenu.Data -is [object[]] -and $insertMenu.Data.Length -eq 1) {
        $createdMenuItemId = [string]$insertMenu.Data[0]["id"]
    }
    Assert-Check "Admin can insert menu_items" ($null -ne $createdMenuItemId) "HTTP $($insertMenu.StatusCode)"

    if ($null -ne $createdMenuItemId) {
        $updateMenu = Invoke-Api -Client $httpClient -Method "PATCH" -Url "$baseUrl/rest/v1/menu_items?id=eq.$createdMenuItemId" -AnonKey $anonKey -BearerToken $adminSession.AccessToken -Prefer "return=representation" -Body @{
            base_price = 28000
        }
        $updatedOk = ($updateMenu.StatusCode -ge 200 -and $updateMenu.StatusCode -lt 300 -and $updateMenu.Data -is [object[]] -and $updateMenu.Data.Length -eq 1 -and [decimal]$updateMenu.Data[0]["base_price"] -eq 28000)
        Assert-Check "Admin can update menu_items price" $updatedOk "HTTP $($updateMenu.StatusCode)"
    }

    $uploadAdmin = Invoke-Api -Client $httpClient -Method "POST" -Url "$baseUrl/storage/v1/object/menu-photos/$uploadedPhotoPath" -AnonKey $anonKey -BearerToken $adminSession.AccessToken -RawBytes $tinyPngBytes -ContentType "image/png"
    Assert-Check "Admin can upload to menu-photos" ($uploadAdmin.StatusCode -ge 200 -and $uploadAdmin.StatusCode -lt 300) "HTTP $($uploadAdmin.StatusCode)"

    # 3. Staff restrictions & order operations
    $staffInsertMenu = Invoke-Api -Client $httpClient -Method "POST" -Url "$baseUrl/rest/v1/menu_items" -AnonKey $anonKey -BearerToken $staffSession.AccessToken -Body @{
        name         = "Blocked Staff Menu"
        slug         = "blocked-staff-" + [Guid]::NewGuid().ToString("N").Substring(0, 6)
        category     = "Coffee"
        base_price   = 10000
        is_available = $false
    }
    Assert-Check "Staff cannot insert menu_items" ($staffInsertMenu.StatusCode -eq 401 -or $staffInsertMenu.StatusCode -eq 403) "HTTP $($staffInsertMenu.StatusCode)"

    $staffUpload = Invoke-Api -Client $httpClient -Method "POST" -Url "$baseUrl/storage/v1/object/menu-photos/blocked-staff-$uploadedPhotoPath" -AnonKey $anonKey -BearerToken $staffSession.AccessToken -RawBytes $tinyPngBytes -ContentType "image/png"
    Assert-Check "Staff cannot upload to menu-photos" ($staffUpload.StatusCode -eq 400 -or $staffUpload.StatusCode -eq 403) "HTTP $($staffUpload.StatusCode)"

    $staffEscalate = Invoke-Api -Client $httpClient -Method "POST" -Url "$baseUrl/rest/v1/rpc/set_user_role" -AnonKey $anonKey -BearerToken $staffSession.AccessToken -Body @{
        p_target_user_id = $custSession.UserId
        p_new_role       = "staff"
    }
    Assert-Check "Staff cannot invoke set_user_role" ($staffEscalate.StatusCode -eq 401 -or $staffEscalate.StatusCode -eq 403) "HTTP $($staffEscalate.StatusCode)"

    $staffReadOrders = Invoke-Api -Client $httpClient -Method "GET" -Url "$baseUrl/rest/v1/orders?select=id,status&limit=5" -AnonKey $anonKey -BearerToken $staffSession.AccessToken
    Assert-Check "Staff can read orders queue" ($staffReadOrders.StatusCode -eq 200) "HTTP $($staffReadOrders.StatusCode)"

    # 4. Customer restrictions & self-escalation guard
    $custInsertMenu = Invoke-Api -Client $httpClient -Method "POST" -Url "$baseUrl/rest/v1/menu_items" -AnonKey $anonKey -BearerToken $custSession.AccessToken -Body @{
        name         = "Blocked Customer Menu"
        slug         = "blocked-cust-" + [Guid]::NewGuid().ToString("N").Substring(0, 6)
        category     = "Coffee"
        base_price   = 10000
        is_available = $false
    }
    Assert-Check "Customer cannot insert menu_items" ($custInsertMenu.StatusCode -eq 401 -or $custInsertMenu.StatusCode -eq 403) "HTTP $($custInsertMenu.StatusCode)"

    $custUpload = Invoke-Api -Client $httpClient -Method "POST" -Url "$baseUrl/storage/v1/object/menu-photos/blocked-cust-$uploadedPhotoPath" -AnonKey $anonKey -BearerToken $custSession.AccessToken -RawBytes $tinyPngBytes -ContentType "image/png"
    Assert-Check "Customer cannot upload to menu-photos" ($custUpload.StatusCode -eq 400 -or $custUpload.StatusCode -eq 403) "HTTP $($custUpload.StatusCode)"

    $custSelfPromote = Invoke-Api -Client $httpClient -Method "PATCH" -Url "$baseUrl/rest/v1/profiles?id=eq.$($custSession.UserId)" -AnonKey $anonKey -BearerToken $custSession.AccessToken -Body @{
        role = "admin"
    }
    Assert-Check "Customer cannot self-escalate profiles.role" ($custSelfPromote.StatusCode -eq 401 -or $custSelfPromote.StatusCode -eq 403) "HTTP $($custSelfPromote.StatusCode)"

    $custRpcPromote = Invoke-Api -Client $httpClient -Method "POST" -Url "$baseUrl/rest/v1/rpc/set_user_role" -AnonKey $anonKey -BearerToken $custSession.AccessToken -Body @{
        p_target_user_id = $custSession.UserId
        p_new_role       = "staff"
    }
    Assert-Check "Customer cannot invoke set_user_role" ($custRpcPromote.StatusCode -eq 401 -or $custRpcPromote.StatusCode -eq 403) "HTTP $($custRpcPromote.StatusCode)"

    # 5. Optional Admin set_user_role verification on a dedicated disposable test account
    if (-not [string]::IsNullOrWhiteSpace($targetCustomerId)) {
        try {
            $promote = Invoke-Api -Client $httpClient -Method "POST" -Url "$baseUrl/rest/v1/rpc/set_user_role" -AnonKey $anonKey -BearerToken $adminSession.AccessToken -Body @{
                p_target_user_id = $targetCustomerId.Trim()
                p_new_role       = "staff"
            }
            $promotedOk = ($promote.StatusCode -eq 200 -and $promote.Data -is [object[]] -and $promote.Data.Length -eq 1 -and [string]$promote.Data[0]["role"] -eq "staff")
            Assert-Check "Admin can promote test account to staff via set_user_role" $promotedOk "HTTP $($promote.StatusCode)"
        } finally {
            $restore = Invoke-Api -Client $httpClient -Method "POST" -Url "$baseUrl/rest/v1/rpc/set_user_role" -AnonKey $anonKey -BearerToken $adminSession.AccessToken -Body @{
                p_target_user_id = $targetCustomerId.Trim()
                p_new_role       = "customer"
            }
            $restoredOk = ($restore.StatusCode -eq 200 -and $restore.Data -is [object[]] -and $restore.Data.Length -eq 1 -and [string]$restore.Data[0]["role"] -eq "customer")
            Assert-Check "Admin can restore test account to customer via set_user_role" $restoredOk "HTTP $($restore.StatusCode)"
        }
    }
}
finally {
    if ($null -ne $adminSession) {
        if ($null -ne $createdMenuItemId) {
            try {
                $null = Invoke-Api -Client $httpClient -Method "DELETE" -Url "$baseUrl/rest/v1/menu_items?id=eq.$createdMenuItemId" -AnonKey $anonKey -BearerToken $adminSession.AccessToken
            } catch {}
        }
        try {
            $null = Invoke-Api -Client $httpClient -Method "DELETE" -Url "$baseUrl/storage/v1/object/menu-photos/$uploadedPhotoPath" -AnonKey $anonKey -BearerToken $adminSession.AccessToken
        } catch {}
    }
    $httpClient.Dispose()
}

if ($script:Failures -gt 0) {
    Write-Host "SUMMARY: $($script:Failures) check(s) failed."
    exit 1
}

Write-Host "SUMMARY: All role matrix checks passed."
exit 0
