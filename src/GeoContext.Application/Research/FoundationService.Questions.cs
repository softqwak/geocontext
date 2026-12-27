namespace GeoContext;

public sealed partial class FoundationService
{
    /// <summary>Создаёт новый вопрос от имени текущего агента и добавляет его в состав исследования.</summary>
    /// <param name="did">DID сеанса.</param>
    /// <param name="researchKey">Текущая версия исследования.</param>
    /// <param name="input">Текст, материалы и политика вопроса.</param>
    /// <param name="ifMatch">ETag исследования.</param>
    /// <returns>Новая версия исследования и созданный вопрос.</returns>
    public QuestionMutationResult AddQuestionToResearch(string did, Address researchKey, AddQuestionInput input,
        string? ifMatch)
    {
        var access = Access(did);
        var research = access.Require(researchKey, ObjectTypes.Research);
        access.RequireSupplement(research);
        CheckIfMatch(research, ifMatch);
        var researchContent = FoundationContent.Parse<ResearchContent>(research.Content);
        var now = DateTimeOffset.UtcNow;
        var questionPolicy = ResolvePolicyForNew(did, input.Policy, research.Policy, research.Key, "inherited", now);
        var questionKey = new Address(Guid.NewGuid(), VersionId.New());
        var prepared = PrepareQuestion(access, new QuestionContent(input.Text, input.Materials ?? [],
            0, input.Statements ?? []));
        var question = MakeSignedVersion(questionKey, ObjectTypes.Question, did, prepared.Content, questionPolicy, [],
            null, null, prepared.Links, did, SignatureRoles.Author, now);
        var newQuestions = new List<Address>(researchContent.Questions) { questionKey };
        var newContent = FoundationContent.ToElement(new ResearchContent(researchContent.Title, newQuestions,
            researchContent.AdditionalFields));
        ValidateContentOrThrow(ObjectTypes.Research, newContent);
        var nextResearch = MakeNextVersion(research, newContent, [.. newQuestions], did, SignatureRoles.Editor, now);
        store.Append(question, nextResearch);
        var current = Access(did);
        return new QuestionMutationResult(ToView(nextResearch, current), ToView(question, current));
    }

    /// <summary>Добавляет в исследование вопрос точной ссылкой на выбранную версию.</summary>
    /// <param name="did">DID сеанса.</param>
    /// <param name="researchKey">Текущая версия исследования.</param>
    /// <param name="input">Ссылка на вопрос.</param>
    /// <param name="ifMatch">ETag исследования.</param>
    /// <returns>Новая версия исследования.</returns>
    public ObjectView LinkQuestionToResearch(string did, Address researchKey, LinkQuestionInput input,
        string? ifMatch)
    {
        var access = Access(did);
        var research = access.Require(researchKey, ObjectTypes.Research);
        access.RequireSupplement(research);
        CheckIfMatch(research, ifMatch);
        var question = access.Require(input.Question, ObjectTypes.Question);
        access.RequireUse(question);
        var content = FoundationContent.Parse<ResearchContent>(research.Content);
        if (content.Questions.Any(x => x.Id == input.Question.Id))
            throw FoundationException.Validation("Вопрос уже входит в исследование.");
        var questions = new List<Address>(content.Questions) { input.Question };
        var nextContent = FoundationContent.ToElement(new ResearchContent(content.Title, questions,
            content.AdditionalFields));
        ValidateContentOrThrow(ObjectTypes.Research, nextContent);
        var next = MakeNextVersion(research, nextContent, [.. questions], did, SignatureRoles.Editor,
            DateTimeOffset.UtcNow);
        store.Append(next);
        return ToView(next, Access(did));
    }

    /// <summary>Создаёт явную подпись соавтора на новой версии объекта без изменения содержания.</summary>
    /// <param name="did">DID сеанса.</param>
    /// <param name="key">Текущая версия объекта.</param>
    /// <param name="ifMatch">ETag текущей версии.</param>
    /// <returns>Новая версия с подписью соавтора.</returns>
    public ObjectView CoauthorObject(string did, Address key, string? ifMatch)
    {
        var access = Access(did);
        var current = access.Require(key);
        if (current.Type is not (ObjectTypes.Research or ObjectTypes.Question or ObjectTypes.Material or
            ObjectTypes.Statement))
            throw FoundationException.Forbidden("Для этого вида объекта соавторство не поддерживается.");
        access.RequireSupplement(current);
        CheckIfMatch(current, ifMatch);
        var (content, links) = current.Type == ObjectTypes.Question
            ? PrepareQuestion(access, FoundationContent.Parse<QuestionContent>(current.Content))
            : (current.Content, current.Links);
        var version = MakeNextVersion(current, content, links, did, SignatureRoles.Coauthor,
            DateTimeOffset.UtcNow);
        store.Append(version);
        return ToView(version, Access(did));
    }

    /// <summary>Изменяет текст вопроса и/или утверждения-контексты; политика и материалы сохраняются.</summary>
    /// <param name="did">DID сеанса.</param>
    /// <param name="key">Текущая версия вопроса.</param>
    /// <param name="input">Новый текст и/или список утверждений-контекстов.</param>
    /// <param name="ifMatch">ETag текущей версии.</param>
    /// <returns>Новая версия вопроса.</returns>
    public ObjectView UpdateQuestion(string did, Address key, UpdateQuestionInput input, string? ifMatch)
    {
        var access = Access(did);
        var current = access.Require(key, ObjectTypes.Question);
        access.RequireSupplement(current);
        CheckIfMatch(current, ifMatch);
        var old = FoundationContent.Parse<QuestionContent>(current.Content);
        return SaveQuestionEdit(access, current, old with
        {
            Text = input.Text ?? old.Text,
            Statements = input.Statements ?? old.Statements
        }, did);
    }

    private ObjectView SaveQuestionEdit(FoundationAccess access, InformationObjectVersion current,
        QuestionContent question, string did)
    {
        var prepared = PrepareQuestion(access, question);
        var version = MakeNextVersion(current, prepared.Content, prepared.Links, did, SignatureRoles.Editor,
            DateTimeOffset.UtcNow);
        store.Append(version);
        return ToView(version, Access(did));
    }

    /// <summary>Привязывает точную версию материала к вопросу.</summary>
    /// <param name="did">DID сеанса.</param>
    /// <param name="questionKey">Текущая версия вопроса.</param>
    /// <param name="input">Ссылка на материал.</param>
    /// <param name="ifMatch">ETag вопроса.</param>
    /// <returns>Новая версия вопроса.</returns>
    public ObjectView AttachMaterial(string did, Address questionKey, AttachMaterialInput input, string? ifMatch)
    {
        var access = Access(did);
        var question = access.Require(questionKey, ObjectTypes.Question);
        access.RequireSupplement(question);
        CheckIfMatch(question, ifMatch);
        var content = FoundationContent.Parse<QuestionContent>(question.Content);
        if (content.Materials.Any(x => x.Id == input.Material.Id))
            throw FoundationException.Validation("Материал уже привязан к вопросу; используйте явное обновление версии.");
        var materials = new List<Address>(content.Materials) { input.Material };
        return SaveQuestionEdit(access, question, content with { Materials = materials }, did);
    }

    /// <summary>Явно переводит привязку вопроса на новую версию того же материала.</summary>
    /// <param name="did">DID сеанса.</param>
    /// <param name="questionKey">Текущая версия вопроса.</param>
    /// <param name="materialId">Идентификатор привязанного материала.</param>
    /// <param name="input">Новая версия материала.</param>
    /// <param name="ifMatch">ETag вопроса.</param>
    /// <returns>Новая версия вопроса.</returns>
    public ObjectView ReplaceMaterialBinding(string did, Address questionKey, Guid materialId,
        AttachMaterialInput input, string? ifMatch)
    {
        if (input.Material.Id != materialId)
            throw FoundationException.Validation("Новая версия должна относиться к тому же материалу.");
        var access = Access(did);
        var question = access.Require(questionKey, ObjectTypes.Question);
        access.RequireSupplement(question);
        CheckIfMatch(question, ifMatch);
        var content = FoundationContent.Parse<QuestionContent>(question.Content);
        var index = content.Materials.FindIndex(x => x.Id == materialId);
        if (index < 0) throw FoundationException.NotFound();
        var materials = new List<Address>(content.Materials);
        materials[index] = input.Material;
        return SaveQuestionEdit(access, question, content with { Materials = materials }, did);
    }

    /// <summary>Отвязывает материал от вопроса новой версией.</summary>
    /// <param name="did">DID сеанса.</param>
    /// <param name="questionKey">Текущая версия вопроса.</param>
    /// <param name="materialId">Идентификатор материала.</param>
    /// <param name="ifMatch">ETag вопроса.</param>
    /// <returns>Новая версия вопроса.</returns>
    public ObjectView DetachMaterial(string did, Address questionKey, Guid materialId, string? ifMatch)
    {
        var access = Access(did);
        var question = access.Require(questionKey, ObjectTypes.Question);
        access.RequireSupplement(question);
        CheckIfMatch(question, ifMatch);
        var content = FoundationContent.Parse<QuestionContent>(question.Content);
        if (!content.Materials.Any(x => x.Id == materialId)) throw FoundationException.NotFound();
        var materials = content.Materials.Where(x => x.Id != materialId).ToList();
        return SaveQuestionEdit(access, question, content with { Materials = materials }, did);
    }

    /// <summary>Создаёт производный вопрос с наследованием авторов и политики исходного.</summary>
    /// <param name="did">DID сеанса.</param>
    /// <param name="sourceKey">Исходная версия вопроса.</param>
    /// <param name="input">Необязательный новый текст.</param>
    /// <returns>Подписанный производный вопрос.</returns>
    public ObjectView DeriveQuestion(string did, Address sourceKey, DeriveQuestionInput input)
    {
        var access = Access(did);
        var source = access.Require(sourceKey, ObjectTypes.Question);
        access.RequireDerive(source);
        var sourceContent = FoundationContent.Parse<QuestionContent>(source.Content);
        var now = DateTimeOffset.UtcNow;
        var prepared = PrepareQuestion(access, sourceContent with { Text = input.Text ?? sourceContent.Text });
        var policy = PolicyDocument.Create(source.Policy.Permissions, source.Policy.AuthorDid,
            new PolicyOrigin("derived", source.Key), now);
        var inherited = InheritAuthors(source.Authors, source.Key);
        var role = inherited.IsEmpty || inherited.Any(a => a.Did == did) ? SignatureRoles.Author : SignatureRoles.Coauthor;
        var key = new Address(Guid.NewGuid(), VersionId.New());
        var question = MakeSignedVersion(key, ObjectTypes.Question, did, prepared.Content, policy, inherited,
            null, source.Key, prepared.Links, did, role, now);
        store.Append(question);
        return ToView(question, Access(did));
    }

    /// <summary>Сохраняет собственный шаблон из версии исследования без запусков и отчётов.</summary>
    /// <param name="did">DID сеанса.</param>
    /// <param name="researchKey">Версия исследования.</param>
    /// <param name="input">Название-заготовка.</param>
    /// <returns>Подписанный шаблон.</returns>
    public ObjectView CreateTemplateFromResearch(string did, Address researchKey, CreateTemplateInput input)
    {
        var access = Access(did);
        var research = access.Require(researchKey, ObjectTypes.Research);
        access.RequireDerive(research);
        var content = FoundationContent.Parse<ResearchContent>(research.Content);
        var now = DateTimeOffset.UtcNow;
        var (versions, questionAddresses) = CloneComposition(access, did, content.Questions, now);
        var policy = PolicyDocument.Create(research.Policy.Permissions, research.Policy.AuthorDid,
            new PolicyOrigin("derived", research.Key), now);
        var inherited = InheritAuthors(research.Authors, research.Key);
        var role = inherited.IsEmpty || inherited.Any(a => a.Did == did) ? SignatureRoles.Author : SignatureRoles.Coauthor;
        var key = new Address(Guid.NewGuid(), VersionId.New());
        var templateContent = FoundationContent.ToElement(new TemplateContent(input.Title ?? content.Title,
            questionAddresses));
        ValidateContentOrThrow(ObjectTypes.Template, templateContent);
        var template = MakeSignedVersion(key, ObjectTypes.Template, did, templateContent, policy, inherited, null,
            research.Key, [.. questionAddresses], did, role, now);
        versions.Add(template);
        store.Append([.. versions]);
        return ToView(template, Access(did));
    }
}
