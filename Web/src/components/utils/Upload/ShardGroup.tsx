import {
    Accordion,
    AccordionButton,
    AccordionItem,
    AccordionPanel,
    Box,
    FormHelperText,
    FormLabel,
    Icon,
    Text,
} from '@chakra-ui/react';
import { t } from 'i18next';
import { AiOutlinePlus } from 'react-icons/ai';
import { Artifact } from '../../../data/Artifact';
import { Project } from '../../../data/Project';
import { useColorScheme } from '../../../hooks/useColorScheme';
import { useApi } from '../../../hooks/Caffeine';
import { useReload } from '../../../hooks/useReload';
import { components } from '../../../schemas/api';
import { toLocalizedString } from '../../../schemas/generic';
import { getPrefered } from '../../../utils/preferedLanguage';
import { FileIcon } from '../FileIcon';
import { Upload } from './Upload';

interface IShardGroupUploadProps {
    project: Project;
    shardBlueprint: components['schemas']['ProjectArtifactShardBlueprintDto'];
    artifact: Artifact;
    kind: components['schemas']['ShardKind'];
    onArtifactsChanged: () => void;
}

export function ShardGroupUpload(props: IShardGroupUploadProps) {
    const {border, bg, bgPage} = useColorScheme();
    const reload = useReload();
    const api = useApi();
    const {
        shardBlueprint: {name, arity, description},
        project,
        artifact,
        kind,
        onArtifactsChanged,
    } = props;

    const filesInGroup = artifact.shards.filter((shard) => shard.kind === kind);
    const artifactProperty = artifact.blueprintSlot === 'film'
        ? 'Film'
        : artifact.blueprintSlot === 'video-annotation'
        ? 'VideoAnnotation'
        : artifact.blueprintSlot === 'bts-photo'
        ? 'BtsPhotos'
        : artifact.blueprintSlot === 'cover-photo'
        ? 'CoverPhotos'
        : undefined;
    const isSubtitles = kind === 'subtitles';

    return (
        <Box borderColor={border} bg={bgPage} borderWidth={1} borderRadius="md" p={4}>
            <FormLabel>{getPrefered(toLocalizedString(name))}</FormLabel>
            <FormHelperText mb={6}>
                {getPrefered(toLocalizedString(description))} {arity && <span>({arity.min}
                {arity.min !== arity.max && '-' + arity.max}×)</span>}
            </FormHelperText>
            {filesInGroup.map((shard, i) => (
                <Box
                    w="100%"
                    borderColor={border}
                    bg={bg}
                    borderWidth={1}
                    borderRadius="md"
                    py={2}
                    px={4}
                    mb={2}
                    key={i}
                >
                    <Text data-testid={`shard-${kind}-file-name`}>
                        <Icon fontSize="1.2em">
                            <FileIcon kind={kind}/>
                        </Icon>{' '}
                        {shard.fileName ?? shard.id}
                    </Text>
                </Box>
            ))}
            {!arity || (filesInGroup.length < arity.max) && (
                <Box w="100%" borderColor={border} bg={bg} borderWidth={1} borderRadius="md" py={4} px={4}>
                    <Accordion allowToggle m={-4}>
                        <AccordionItem borderWidth="0 !important">
                            <AccordionButton data-testid={`shard-${kind}-add-file`} color={'gray.500'}>
                                <Box as="span" flex="1" textAlign="left">
                                    <Icon fontSize="1.2em">
                                        <AiOutlinePlus/>
                                    </Icon>{' '}
                                    {t('artifact.addFile').toString()}
                                </Box>
                            </AccordionButton>
                            <AccordionPanel pb={4}>
                                <Upload
                                    title={getPrefered(toLocalizedString(name))?.toLowerCase() ?? ""}
                                    projectId={project.id}
                                    shardKind={kind as any}
                                    artifactId={isSubtitles ? undefined : artifact.id}
                                    artifactProperty={isSubtitles ? undefined : artifactProperty}
                                    sourceShardId={isSubtitles ? artifact.id : undefined}
                                    linkType={isSubtitles ? 'media:shard-link/subtitles' : undefined}
                                    maxSize={artifact.blueprintSlot === 'license-file' ? 10 * 1024 * 1024 : undefined}
                                    onUploaded={async (id) => {
                                        const response = await api.shards.getById(id);
                                        if (response.status !== 200) {
                                            throw new Error('Failed to fetch the uploaded shard metadata.');
                                        }

                                        artifact.shards.push(response.data);
                                        reload();
                                        onArtifactsChanged();
                                    }}
                                    repeatable
                                />
                            </AccordionPanel>
                        </AccordionItem>
                    </Accordion>
                </Box>
            )}
        </Box>
    );
}
