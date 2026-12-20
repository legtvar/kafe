import { t } from 'i18next';
import { useSearchParams } from 'react-router-dom';
import { components } from '../../schemas/api';
import { useTitle } from '../../utils/useTitle';
import { Error } from '../utils/Error';

interface IServerErrorProps {}

export function ServerError(props: IServerErrorProps) {
    const [searchParams] = useSearchParams();
    const title = searchParams.get('title') ?? t('error.title');
    const detail = searchParams.get('detail') ?? t('error.subtitle');
    const error: components['schemas']['KafeProblemDetails'] = {
        title,
        detail,
        diagnostic: {
            type: 'common:diagnostic/generic-error',
            title,
            message: detail,
            severity: 'error',
            language: 'iv',
            arguments: {},
            children: [],
        },
    };
    useTitle(t('title.error', { error: title }));

    return <Error error={error} />;
}
