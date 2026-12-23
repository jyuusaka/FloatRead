param([Parameter(Mandatory)][string]$Jar)
$ErrorActionPreference='Stop'
if (!(Test-Path $Jar)) {
    Invoke-WebRequest 'https://repo.maven.apache.org/maven2/org/jsoup/jsoup/1.18.3/jsoup-1.18.3.jar' -OutFile $Jar
}
if ((Get-FileHash $Jar).Hash -ne '5BE1CCD3228AE5FD6EED1BD6D827BAC2BC65B91C20E9957D16EA65F739F15302') { throw 'Unexpected jsoup.jar' }
