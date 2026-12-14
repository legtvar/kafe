import { components } from '../schemas/api';
import { localizedString } from '../schemas/generic';
import { getPrefered } from '../utils/preferedLanguage';
import { AbstractType } from './AbstractType';
import { Serializer } from './serialize/Serializer';

export class Author extends AbstractType {
    public name!: string;
    public globalPermissions!: components['schemas']['Permission'];
    public userPermissions!: components['schemas']['Permission'][];
    public bio!: localizedString;
    public email!: string;
    public phone!: string;
    public uco!: string;

    public getBio(): string | null {
        return getPrefered(this.bio);
    }

    public constructor(struct: components['schemas']['AuthorListDto'] | components['schemas']['AuthorDetailDto']) {
        super();
        Object.assign(this, struct);
    }

    serialize(): components['schemas']['AuthorCreationDto'];
    serialize(changesOnly: true): components['schemas']['AuthorEditDto'];
    serialize(changesOnly: boolean = false): components['schemas']['AuthorCreationDto'] | components['schemas']['AuthorEditDto'] {
        return new Serializer(this, changesOnly).add('name').add('bio').add('uco').add('email').add('phone').build();
    }
}
