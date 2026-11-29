[CmdletBinding()]
param(
    [switch]$Interactive
)

$ErrorActionPreference = "Stop"

Add-Type -AssemblyName System.Net.Http
Add-Type -AssemblyName System.Web.Extensions

$jsonSerializer = New-Object System.Web.Script.Serialization.JavaScriptSerializer

function Read-PlainFromSecurePrompt {
    param([Parameter(Mandatory = $true)][string]$PromptText)
    $sec = Read-Host -Prompt $PromptText -AsSecureString
    $ptr = [IntPtr]::Zero
    try {
        $ptr = [System.Runtime.InteropServices.Marshal]::SecureStringToBSTR($sec)
        $plain = [System.Runtime.InteropServices.Marshal]::PtrToStringBSTR($ptr)
        if ([string]::IsNullOrWhiteSpace($plain)) {
            throw "Input cannot be empty."
        }
        return $plain
    } finally {
        if ($ptr -ne [IntPtr]::Zero) {
            [System.Runtime.InteropServices.Marshal]::ZeroFreeBSTR($ptr)
        }
        if ($null -ne $sec) {
            $sec.Dispose()
        }
    }
}

function Get-ConfigValue {
    param(
        [Parameter(Mandatory = $true)][string]$EnvName,
        [string]$FallbackValue = "",
        [string]$PromptLabel = "",
        [string]$DefaultPromptValue = "",
        [switch]$IsSecret
    )

    $envVal = [Environment]::GetEnvironmentVariable($EnvName)
    if (-not [string]::IsNullOrWhiteSpace($envVal)) {
        return $envVal.Trim()
    }
    if (-not [string]::IsNullOrWhiteSpace($FallbackValue)) {
        return $FallbackValue.Trim()
    }
    if ($Interactive -and -not [string]::IsNullOrWhiteSpace($PromptLabel)) {
        if ($IsSecret) {
            return (Read-PlainFromSecurePrompt -PromptText $PromptLabel)
        }
        if (-not [string]::IsNullOrWhiteSpace($DefaultPromptValue)) {
            $entered = Read-Host -Prompt "$PromptLabel [default: $DefaultPromptValue]"
            if ([string]::IsNullOrWhiteSpace($entered)) {
                return $DefaultPromptValue
            }
            return $entered.Trim()
        }
        $entered = Read-Host -Prompt $PromptLabel
        if ([string]::IsNullOrWhiteSpace($entered)) {
            throw "Input for $EnvName cannot be empty."
        }
        return $entered.Trim()
    }
    throw "Missing required environment variable: $EnvName"
}

function Parse-JsonSafe {
    param([string]$Raw)
    if ([string]::IsNullOrWhiteSpace($Raw)) {
        return $null
    }
    return $jsonSerializer.DeserializeObject($Raw)
}

function Get-Sha256Hex {
    param([byte[]]$Bytes)
    $sha = [System.Security.Cryptography.SHA256]::Create()
    try {
        $hashBytes = $sha.ComputeHash($Bytes)
        return ([BitConverter]::ToString($hashBytes)).Replace("-", "").ToLowerInvariant()
    } finally {
        $sha.Dispose()
    }
}

function Invoke-Api {
    param(
        [Parameter(Mandatory = $true)][System.Net.Http.HttpClient]$Client,
        [Parameter(Mandatory = $true)][string]$Method,
        [Parameter(Mandatory = $true)][string]$Url,
        [string]$AnonKey = "",
        [string]$BearerToken = "",
        [object]$Body = $null,
        [byte[]]$RawBytes = $null,
        [string]$ContentType = "application/json",
        [string]$Prefer = ""
    )

    $request = New-Object System.Net.Http.HttpRequestMessage([System.Net.Http.HttpMethod]::new($Method), $Url)
    if (-not [string]::IsNullOrWhiteSpace($AnonKey)) {
        $request.Headers.Add("apikey", $AnonKey)
    }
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
    $rawBytesResp = $response.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult()
    $rawBody = ""
    $parsedData = $null
    if ($null -ne $rawBytesResp -and $rawBytesResp.Length -gt 0 -and -not ($ContentType -eq "application/octet-stream")) {
        $respMedia = ""
        if ($null -ne $response.Content.Headers.ContentType) {
            $respMedia = $response.Content.Headers.ContentType.MediaType
        }
        if ([string]::IsNullOrWhiteSpace($respMedia) -or $respMedia -like "*json*" -or $respMedia -like "text/*") {
            $rawBody = [System.Text.Encoding]::UTF8.GetString($rawBytesResp)
            if ($respMedia -like "*json*" -or ($rawBody.TrimStart().StartsWith("{") -or $rawBody.TrimStart().StartsWith("[") -or $rawBody.Trim() -in @("true", "false"))) {
                try { $parsedData = Parse-JsonSafe -Raw $rawBody } catch {}
            }
        }
    }

    return [pscustomobject]@{
        StatusCode = [int]$response.StatusCode
        RawBody    = $rawBody
        RawBytes   = $rawBytesResp
        Data       = $parsedData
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
        throw "Login failed for account '$Email' (HTTP $($res.StatusCode))."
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

$fallbackUrl = ""
$fallbackKey = ""
if ($Interactive) {
    $repoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
    $appCfgPath = Join-Path $repoRoot "CuppaClub\appsettings.json"
    if (Test-Path $appCfgPath) {
        $appCfg = Parse-JsonSafe -Raw (Get-Content -Path $appCfgPath -Raw)
        if ($null -ne $appCfg) {
            if ($appCfg.ContainsKey("SupabaseUrl")) { $fallbackUrl = [string]$appCfg["SupabaseUrl"] }
            if ($appCfg.ContainsKey("SupabaseAnonKey")) { $fallbackKey = [string]$appCfg["SupabaseAnonKey"] }
        }
    }
}

$baseUrl = (Get-ConfigValue -EnvName "CUPPACLUB_SUPABASE_URL" -FallbackValue $fallbackUrl -PromptLabel "Supabase Project URL").TrimEnd('/')
$anonKey = Get-ConfigValue -EnvName "CUPPACLUB_SUPABASE_ANON_KEY" -FallbackValue $fallbackKey -PromptLabel "Supabase Anon/Publishable Key" -IsSecret
$adminEmail = Get-ConfigValue -EnvName "TEST_ADMIN_EMAIL" -PromptLabel "Admin Email" -DefaultPromptValue "ajafikri999@gmail.com"
$adminPassword = Get-ConfigValue -EnvName "TEST_ADMIN_PASSWORD" -PromptLabel "Admin Password (hidden)" -IsSecret
$staffEmail = Get-ConfigValue -EnvName "TEST_STAFF_EMAIL" -PromptLabel "Test Staff Email"
$staffPassword = Get-ConfigValue -EnvName "TEST_STAFF_PASSWORD" -PromptLabel "Test Staff Password (hidden)" -IsSecret
$custEmail = Get-ConfigValue -EnvName "TEST_CUSTOMER_EMAIL" -PromptLabel "Test Customer Email"
$custPassword = Get-ConfigValue -EnvName "TEST_CUSTOMER_PASSWORD" -PromptLabel "Test Customer Password (hidden)" -IsSecret
$targetCustomerId = [Environment]::GetEnvironmentVariable("TEST_TARGET_CUSTOMER_ID")

$httpClient = New-Object System.Net.Http.HttpClient
$httpClient.Timeout = [TimeSpan]::FromSeconds(15)

$createdMenuItemId = $null
$uploadedPhotoPath = "verify-test/role-matrix-$([Guid]::NewGuid().ToString('N').Substring(0, 12)).png"
$staffBlockedPhotoPath = "verify-test/blocked-staff-$([Guid]::NewGuid().ToString('N').Substring(0, 8)).png"
$custBlockedPhotoPath = "verify-test/blocked-cust-$([Guid]::NewGuid().ToString('N').Substring(0, 8)).png"
$photoExistsOnServer = $false
$adminSession = $null

# Two distinct valid 1x1 PNG payloads so upload vs update/replace hash changes are provable
$pngV1Bytes = [Convert]::FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAAAXNSR0IArs4c6QAAAARnQU1BAACxjwv8YQUAAAAJcEhZcwAADsMAAA7DAcdvqGQAAAANSURBVBhXY/jPwPAfAAUAAf+mXJtdAAAAAElFTkSuQmCC")
$pngV2Bytes = [Convert]::FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAAAXNSR0IArs4c6QAAAARnQU1BAACxjwv8YQUAAAAJcEhZcwAADsMAAA7DAcdvqGQAAAANSURBVBhXY2Bg+P8fAAMCAf/Jsq3uAAAAAElFTkSuQmCC")
$hashV1 = Get-Sha256Hex -Bytes $pngV1Bytes
$hashV2 = Get-Sha256Hex -Bytes $pngV2Bytes

try {
    $adminSession = Sign-In -Client $httpClient -BaseUrl $baseUrl -AnonKey $anonKey -Email $adminEmail -Password $adminPassword
    $staffSession = Sign-In -Client $httpClient -BaseUrl $baseUrl -AnonKey $anonKey -Email $staffEmail -Password $staffPassword
    $custSession = Sign-In -Client $httpClient -BaseUrl $baseUrl -AnonKey $anonKey -Email $custEmail -Password $custPassword

    # Clear password variables immediately after obtaining JWTs
    $adminPassword = $null
    $staffPassword = $null
    $custPassword = $null

    # 1. Role RPC verification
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

    # 2. Admin catalog write verification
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

    # 3. Storage API full matrix (Admin upload/replace/delete vs Staff & Customer blocked + integrity unchanged)
    $publicPhotoUrl = "$baseUrl/storage/v1/object/public/menu-photos/$uploadedPhotoPath"

    $uploadAdmin = Invoke-Api -Client $httpClient -Method "POST" -Url "$baseUrl/storage/v1/object/menu-photos/$uploadedPhotoPath" -AnonKey $anonKey -BearerToken $adminSession.AccessToken -RawBytes $pngV1Bytes -ContentType "image/png"
    $uploadOk = ($uploadAdmin.StatusCode -ge 200 -and $uploadAdmin.StatusCode -lt 300)
    if ($uploadOk) { $photoExistsOnServer = $true }
    $getV1 = Invoke-Api -Client $httpClient -Method "GET" -Url $publicPhotoUrl -ContentType "application/octet-stream"
    $getV1Hash = if ($null -ne $getV1.RawBytes -and $getV1.RawBytes.Length -gt 0) { Get-Sha256Hex -Bytes $getV1.RawBytes } else { "" }
    Assert-Check "Storage Admin upload (POST) & public hash matches V1" ($uploadOk -and $getV1.StatusCode -eq 200 -and $getV1Hash -eq $hashV1) "POST $($uploadAdmin.StatusCode), GET $($getV1.StatusCode)"

    $replaceAdmin = Invoke-Api -Client $httpClient -Method "PUT" -Url "$baseUrl/storage/v1/object/menu-photos/$uploadedPhotoPath" -AnonKey $anonKey -BearerToken $adminSession.AccessToken -RawBytes $pngV2Bytes -ContentType "image/png"
    $getV2 = Invoke-Api -Client $httpClient -Method "GET" -Url "$publicPhotoUrl" -ContentType "application/octet-stream"
    $getV2Hash = if ($null -ne $getV2.RawBytes -and $getV2.RawBytes.Length -gt 0) { Get-Sha256Hex -Bytes $getV2.RawBytes } else { "" }
    Assert-Check "Storage Admin update/replace (PUT) & hash matches V2" ($replaceAdmin.StatusCode -ge 200 -and $replaceAdmin.StatusCode -lt 300 -and $getV2.StatusCode -eq 200 -and $getV2Hash -eq $hashV2) "PUT $($replaceAdmin.StatusCode), GET $($getV2.StatusCode)"

    # Staff Storage negative checks (POST, PUT, DELETE) + unchanged verification
    $staffUpload = Invoke-Api -Client $httpClient -Method "POST" -Url "$baseUrl/storage/v1/object/menu-photos/$staffBlockedPhotoPath" -AnonKey $anonKey -BearerToken $staffSession.AccessToken -RawBytes $pngV1Bytes -ContentType "image/png"
    Assert-Check "Storage Staff upload (POST) rejected" ($staffUpload.StatusCode -in @(400, 401, 403)) "HTTP $($staffUpload.StatusCode)"

    $staffReplace = Invoke-Api -Client $httpClient -Method "PUT" -Url "$baseUrl/storage/v1/object/menu-photos/$uploadedPhotoPath" -AnonKey $anonKey -BearerToken $staffSession.AccessToken -RawBytes $pngV1Bytes -ContentType "image/png"
    $afterStaffPut = Invoke-Api -Client $httpClient -Method "GET" -Url $publicPhotoUrl -ContentType "application/octet-stream"
    $afterStaffPutHash = if ($null -ne $afterStaffPut.RawBytes -and $afterStaffPut.RawBytes.Length -gt 0) { Get-Sha256Hex -Bytes $afterStaffPut.RawBytes } else { "" }
    Assert-Check "Storage Staff replace (PUT) rejected & object unchanged" ($staffReplace.StatusCode -in @(400, 401, 403) -and $afterStaffPut.StatusCode -eq 200 -and $afterStaffPutHash -eq $hashV2) "PUT $($staffReplace.StatusCode), GET $($afterStaffPut.StatusCode)"

    $staffDelete = Invoke-Api -Client $httpClient -Method "DELETE" -Url "$baseUrl/storage/v1/object/menu-photos/$uploadedPhotoPath" -AnonKey $anonKey -BearerToken $staffSession.AccessToken
    $afterStaffDel = Invoke-Api -Client $httpClient -Method "GET" -Url $publicPhotoUrl -ContentType "application/octet-stream"
    $afterStaffDelHash = if ($null -ne $afterStaffDel.RawBytes -and $afterStaffDel.RawBytes.Length -gt 0) { Get-Sha256Hex -Bytes $afterStaffDel.RawBytes } else { "" }
    Assert-Check "Storage Staff delete (DELETE) rejected & object intact" ($staffDelete.StatusCode -in @(400, 401, 403, 404) -and $afterStaffDel.StatusCode -eq 200 -and $afterStaffDelHash -eq $hashV2) "DEL $($staffDelete.StatusCode), GET $($afterStaffDel.StatusCode)"

    # Customer Storage negative checks (POST, PUT, DELETE) + unchanged verification
    $custUpload = Invoke-Api -Client $httpClient -Method "POST" -Url "$baseUrl/storage/v1/object/menu-photos/$custBlockedPhotoPath" -AnonKey $anonKey -BearerToken $custSession.AccessToken -RawBytes $pngV1Bytes -ContentType "image/png"
    Assert-Check "Storage Customer upload (POST) rejected" ($custUpload.StatusCode -in @(400, 401, 403)) "HTTP $($custUpload.StatusCode)"

    $custReplace = Invoke-Api -Client $httpClient -Method "PUT" -Url "$baseUrl/storage/v1/object/menu-photos/$uploadedPhotoPath" -AnonKey $anonKey -BearerToken $custSession.AccessToken -RawBytes $pngV1Bytes -ContentType "image/png"
    $afterCustPut = Invoke-Api -Client $httpClient -Method "GET" -Url $publicPhotoUrl -ContentType "application/octet-stream"
    $afterCustPutHash = if ($null -ne $afterCustPut.RawBytes -and $afterCustPut.RawBytes.Length -gt 0) { Get-Sha256Hex -Bytes $afterCustPut.RawBytes } else { "" }
    Assert-Check "Storage Customer replace (PUT) rejected & object unchanged" ($custReplace.StatusCode -in @(400, 401, 403) -and $afterCustPut.StatusCode -eq 200 -and $afterCustPutHash -eq $hashV2) "PUT $($custReplace.StatusCode), GET $($afterCustPut.StatusCode)"

    $custDelete = Invoke-Api -Client $httpClient -Method "DELETE" -Url "$baseUrl/storage/v1/object/menu-photos/$uploadedPhotoPath" -AnonKey $anonKey -BearerToken $custSession.AccessToken
    $afterCustDel = Invoke-Api -Client $httpClient -Method "GET" -Url $publicPhotoUrl -ContentType "application/octet-stream"
    $afterCustDelHash = if ($null -ne $afterCustDel.RawBytes -and $afterCustDel.RawBytes.Length -gt 0) { Get-Sha256Hex -Bytes $afterCustDel.RawBytes } else { "" }
    Assert-Check "Storage Customer delete (DELETE) rejected & object intact" ($custDelete.StatusCode -in @(400, 401, 403, 404) -and $afterCustDel.StatusCode -eq 200 -and $afterCustDelHash -eq $hashV2) "DEL $($custDelete.StatusCode), GET $($afterCustDel.StatusCode)"

    # Admin explicit delete + verify gone
    $deleteAdmin = Invoke-Api -Client $httpClient -Method "DELETE" -Url "$baseUrl/storage/v1/object/menu-photos/$uploadedPhotoPath" -AnonKey $anonKey -BearerToken $adminSession.AccessToken
    $afterAdminDel = Invoke-Api -Client $httpClient -Method "GET" -Url $publicPhotoUrl -ContentType "application/octet-stream"
    $deletedOk = ($deleteAdmin.StatusCode -ge 200 -and $deleteAdmin.StatusCode -lt 300 -and $afterAdminDel.StatusCode -in @(400, 404))
    if ($deletedOk) { $photoExistsOnServer = $false }
    Assert-Check "Storage Admin delete (DELETE) succeeds & public GET returns 400/404" $deletedOk "DEL $($deleteAdmin.StatusCode), GET $($afterAdminDel.StatusCode)"

    # 4. Staff catalog, RPC & orders column-level restrictions
    $staffInsertMenu = Invoke-Api -Client $httpClient -Method "POST" -Url "$baseUrl/rest/v1/menu_items" -AnonKey $anonKey -BearerToken $staffSession.AccessToken -Body @{
        name         = "Blocked Staff Menu"
        slug         = "blocked-staff-" + [Guid]::NewGuid().ToString("N").Substring(0, 6)
        category     = "Coffee"
        base_price   = 10000
        is_available = $false
    }
    Assert-Check "Staff cannot insert menu_items" ($staffInsertMenu.StatusCode -in @(401, 403)) "HTTP $($staffInsertMenu.StatusCode)"

    $staffEscalate = Invoke-Api -Client $httpClient -Method "POST" -Url "$baseUrl/rest/v1/rpc/set_user_role" -AnonKey $anonKey -BearerToken $staffSession.AccessToken -Body @{
        p_target_user_id = $custSession.UserId
        p_new_role       = "staff"
    }
    Assert-Check "Staff cannot invoke set_user_role" ($staffEscalate.StatusCode -in @(401, 403)) "HTTP $($staffEscalate.StatusCode)"

    $staffReadOrders = Invoke-Api -Client $httpClient -Method "GET" -Url "$baseUrl/rest/v1/orders?select=id,status&limit=5" -AnonKey $anonKey -BearerToken $staffSession.AccessToken
    Assert-Check "Staff can read orders queue" ($staffReadOrders.StatusCode -eq 200) "HTTP $($staffReadOrders.StatusCode)"

    if ($staffReadOrders.StatusCode -eq 200 -and $staffReadOrders.Data -is [object[]] -and $staffReadOrders.Data.Length -gt 0) {
        $sampleOrderId = [string]$staffReadOrders.Data[0]["id"]
        $staffSensitiveOrderPatch = Invoke-Api -Client $httpClient -Method "PATCH" -Url "$baseUrl/rest/v1/orders?id=eq.$sampleOrderId" -AnonKey $anonKey -BearerToken $staffSession.AccessToken -Body @{
            discount_amount = 99999
        }
        Assert-Check "Staff cannot PATCH orders.discount_amount" ($staffSensitiveOrderPatch.StatusCode -in @(401, 403)) "HTTP $($staffSensitiveOrderPatch.StatusCode)"
    }

    # 5. Customer restrictions & self-escalation guard
    $custInsertMenu = Invoke-Api -Client $httpClient -Method "POST" -Url "$baseUrl/rest/v1/menu_items" -AnonKey $anonKey -BearerToken $custSession.AccessToken -Body @{
        name         = "Blocked Customer Menu"
        slug         = "blocked-cust-" + [Guid]::NewGuid().ToString("N").Substring(0, 6)
        category     = "Coffee"
        base_price   = 10000
        is_available = $false
    }
    Assert-Check "Customer cannot insert menu_items" ($custInsertMenu.StatusCode -in @(401, 403)) "HTTP $($custInsertMenu.StatusCode)"

    $custSelfPromote = Invoke-Api -Client $httpClient -Method "PATCH" -Url "$baseUrl/rest/v1/profiles?id=eq.$($custSession.UserId)" -AnonKey $anonKey -BearerToken $custSession.AccessToken -Body @{
        role = "admin"
    }
    Assert-Check "Customer cannot self-escalate profiles.role" ($custSelfPromote.StatusCode -in @(401, 403)) "HTTP $($custSelfPromote.StatusCode)"

    $custRpcPromote = Invoke-Api -Client $httpClient -Method "POST" -Url "$baseUrl/rest/v1/rpc/set_user_role" -AnonKey $anonKey -BearerToken $custSession.AccessToken -Body @{
        p_target_user_id = $custSession.UserId
        p_new_role       = "staff"
    }
    Assert-Check "Customer cannot invoke set_user_role" ($custRpcPromote.StatusCode -in @(401, 403)) "HTTP $($custRpcPromote.StatusCode)"

    # 6. Optional Admin set_user_role verification on a dedicated disposable test account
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
    $adminPassword = $null
    $staffPassword = $null
    $custPassword = $null
    if ($null -ne $adminSession) {
        if ($null -ne $createdMenuItemId) {
            try {
                $null = Invoke-Api -Client $httpClient -Method "DELETE" -Url "$baseUrl/rest/v1/menu_items?id=eq.$createdMenuItemId" -AnonKey $anonKey -BearerToken $adminSession.AccessToken
            } catch {}
        }
        if ($photoExistsOnServer) {
            try {
                $null = Invoke-Api -Client $httpClient -Method "DELETE" -Url "$baseUrl/storage/v1/object/menu-photos/$uploadedPhotoPath" -AnonKey $anonKey -BearerToken $adminSession.AccessToken
            } catch {}
        }
    }
    $httpClient.Dispose()
}

if ($script:Failures -gt 0) {
    Write-Host "SUMMARY: $($script:Failures) check(s) failed."
    exit 1
}

Write-Host "SUMMARY: All role matrix and Storage API checks passed."
exit 0
