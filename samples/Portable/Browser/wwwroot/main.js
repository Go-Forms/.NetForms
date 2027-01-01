import { dotnet } from './_framework/dotnet.js';

try {
    const runtime = await dotnet.withDiagnosticTracing(false).create();
    runtime.setModuleImports('netforms', {
        download(name, bytes) {
            const url = URL.createObjectURL(new Blob([bytes], { type: 'application/octet-stream' }));
            const link = document.createElement('a');
            link.href = url;
            link.download = name;
            document.body.appendChild(link);
            try {
                link.click();
            } finally {
                link.remove();
                // Allow the browser to start reading the URL before releasing the Blob.
                setTimeout(() => URL.revokeObjectURL(url), 30000);
            }
        }
    });
    // Avalonia returns from Main after attaching the view. Keep .NET alive for browser events.
    await runtime.runMain();
} catch (error) {
    console.error(error);
    document.getElementById('out').style.display = 'none';
    document.getElementById('error').textContent = String(error);
}
