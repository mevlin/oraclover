To build use:

<pre>dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true</pre>

It will make an exe file with a version tag in ./releases