import { dotnet } from './_framework/dotnet.js'

const runtime = await dotnet
    .withApplicationArgumentsFromQuery()
    .create();

await runtime.runMain();
document.getElementById('splash')?.remove();
