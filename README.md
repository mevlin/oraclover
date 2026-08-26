To build use:

<pre>
dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true
</pre>

If the Version tag in Oraclover.csproj is 26.8.0.1:
+ the window title will be <b>Oraclover v26.8.0.1</b>
+ the file <b>Oraclover_v26.8.0.1.exe</b> will be created in ./releases/
