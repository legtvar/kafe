import {
    Box,
    BoxProps,
    Button,
} from '@chakra-ui/react';
import { useMemo, useState } from "react";
import JSZip from 'jszip';
import { HiAdjustments, HiOutlineX } from "react-icons/hi";

export async function loadScripts(zipBlob: Blob): Promise<string> {
    const archive = await JSZip.loadAsync(zipBlob);
    
    const scripts = await Promise.all(Object.entries(archive.files).filter(([path, entry]) =>
        !entry.dir && path.endsWith(".js") && !path.endsWith("p5.js") && !path.endsWith("p5.min.js") && !path.endsWith("p5.sound.min.js")
    ).map(([, entry]) => entry.async('string')));
    
    const replaced = await importBlobData(archive, scripts.map((script) => `<script>${script}</script>`).join(''));

    return replaced;
}

async function importBlobData(archive: JSZip, scripts: string): Promise<string>
{
    for (const [path, entry] of Object.entries(archive.files))
    {
        const filename = path.replace(/^.*\//, "");
        if (scripts.search(new RegExp(`["'\/]${filename}`)) != -1)
        {
            const url = URL.createObjectURL(await entry.async("blob"));
            const escaped = filename.replace(/([\.\?\*\+\^\$\[\]\\\/\(\)\{\}\|\-])/g, "\\$1");
            const re = new RegExp(`[^"']*${escaped}`, "g");
            scripts = scripts.replaceAll(re, `${url}`);
        }
    }
    console.log(scripts);

    return scripts;
}

interface IGenerativeScriptProps extends BoxProps {
    scripts: string
}

export function GenerativeScript({ scripts }: IGenerativeScriptProps)
{
    const [menuOpen, setMenuOpen] = useState(false);
    const [reset, setReset] = useState(false);
    const htmlContent = useMemo(() => {
        return `
            <!DOCTYPE html>
            <html lang="en">
                <head>
                    <script src="https://cdn.jsdelivr.net/npm/p5@2.3.2/lib/p5.js"></script>
                    <script src="https://cdn.jsdelivr.net/npm/p5.sound@0.4.1/dist/p5.sound.min.js"></script>
                    <meta charset="utf-8" />
                    <style>
                        body {
                            margin: 0;
                        }
                        .p5Canvas {
                            display: block;
                            border: none;
                        }
                    </style>
                </head>
                <body>
                    ${scripts}
                </body>
            </html>
            `}, [scripts, reset]);

    
    if (menuOpen)
    {
        return (<Box 
                    width={'80%'}
                    height={'80%'}
                    background="black">
                        <Box
                            width={'25%'}
                            height={'80%'}
                            position={'fixed'}
                            display={'block'}
                            backgroundColor='#a0a0a080'>
                                
                                <Button
                                    onClick={() => setMenuOpen(false)}>
                                        <HiOutlineX/>
                                </Button>
                                <Button
                                    onClick={() => setReset(!reset)}>
                                        reset
                                </Button>
                        </Box>
                        <iframe 
                            srcDoc={htmlContent}
                            title='p5.js-sketch'
                            sandbox='allow-scripts allow-same-origin'
                            width='100%'
                            height='100%'
                        />
                </Box>);
    }

    return (<Box 
                width={'80%'}
                height={'80%'}
                background="black">
                    <Button
                        backgroundColor='#a0a0a080'
                        position='fixed'
                        display='block'
                        onClick={() => setMenuOpen(true)}>
                            <HiAdjustments/>
                    </Button>
                    <iframe 
                        srcDoc={htmlContent}
                        title='p5.js-sketch'
                        sandbox='allow-scripts allow-same-origin'
                        width='100%'
                        height='100%'
                    />
            </Box>);
}