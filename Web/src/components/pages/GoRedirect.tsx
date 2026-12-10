import { Navigate, useParams } from 'react-router-dom';
import { Status } from '../utils/Status';
import { FffimuLibrary } from './temp/FffimuLibrary';

interface IGoRedirectProps {}

export function GoRedirect(props: IGoRedirectProps) {
    const { slug } = useParams();

    console.log(`Slug id: "${slug}"`);

    if (!slug) {
        return <Status statusCode={404} embeded />;
    }

    // TODO: pull from the endpoint

    switch (slug) {
        case 'fffi2023':
            return <Navigate to="/auth/groups/CafMk2sO9fL/create" />;
        case 'fffimu-library':
            return <FffimuLibrary />

        default:
            return <Navigate to="/" />;
    }
}
