import { Box, Heading, Link, Text } from "@chakra-ui/react";

export function FffimuLibrary() {
    return <Box m={8} gap={4} display="flex" flexDirection="column">
    <Heading>FFFI MU Library</Heading>
    <Text>
        If you're reading this, you likely tried to access some of the archived FFFI MU media form the library at FI MU and you either don't have a CD-ROM anymore or you've discovered that some of the disks and drives are corrupted.
    </Text>
    <Text>
        This page will host disk images of these library items. However, right not, it's only work in progress. If you really, really need this media, <Link href="mailto:kafe@fi.muni.cz">contact us</Link>.
    </Text>
    </Box>
}
