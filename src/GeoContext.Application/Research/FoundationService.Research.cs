namespace GeoContext;

public sealed partial class FoundationService
{
    /// <summary>Запускает стартовый сценарий: пустое исследование, шаблон или копия.</summary>
    /// <param name="did">DID сеанса.</param>
    /// <param name="input">Параметры старта.</param>
    /// <returns>Созданное исследование и первый вопрос/черновик.</returns>
    public StartResearchResult StartResearch(string did, StartResearchInput input)
    {
        var now = DateTimeOffset.UtcNow;
        var access = Access(did);
        return input.Mode switch
        {
            "empty" => StartEmpty(did, access, input, now),
            "template" => StartFromTemplate(did, access, input, now),
            "copy" => StartFromCopy(did, access, input, now),
            _ => throw FoundationException.Validation("Режим старта должен быть empty, template или copy.")
        };
    }

    private StartResearchResult StartEmpty(string did, FoundationAccess access, StartResearchInput input,
        DateTimeOffset now)
    {
        var researchId = Guid.NewGuid();
        var questionId = Guid.NewGuid();
        var researchKey = new Address(researchId, VersionId.New());
        var questionKey = new Address(questionId, VersionId.New());
        var researchPolicy = ResolvePolicyForNew(did, input.Policy, null, null, "inherited", now);
        var questionPolicy = ResolvePolicyForNew(did, input.QuestionPolicy, researchPolicy, researchKey,
            "inherited", now);
        var prepared = PrepareQuestion(access, new QuestionContent(input.FirstQuestionText ?? "", []));
        var question = MakeSignedVersion(questionKey, ObjectTypes.Question, did, prepared.Content, questionPolicy, [],
            null, null, prepared.Links, did, SignatureRoles.Author, now);
        var researchContent = FoundationContent.ToElement(new ResearchContent(input.Title ?? "", [questionKey],
            input.AdditionalFields));
        ValidateContentOrThrow(ObjectTypes.Research, researchContent);
        var research = MakeSignedVersion(researchKey, ObjectTypes.Research, did, researchContent, researchPolicy, [],
            null, null, [questionKey], did, SignatureRoles.Author, now);
        store.Append(question, research);
        var current = Access(did);
        return new StartResearchResult(ToView(research, current), null, ToView(question, current));
    }

    private (List<InformationObjectVersion> Versions, List<Address> Questions) CloneComposition(FoundationAccess access,
        string did, IEnumerable<Address> sourceQuestions, DateTimeOffset now)
    {
        var versions = new List<InformationObjectVersion>();
        var questionAddresses = new List<Address>();
        var materials = new Dictionary<Address, Address>();
        foreach (var sourceQuestionAddress in sourceQuestions)
        {
            var sourceQuestion = store.Find(sourceQuestionAddress) ??
                                 throw FoundationException.Validation("Ссылка на вопрос недоступна.");
            if (sourceQuestion.Type != ObjectTypes.Question)
                throw FoundationException.Validation("Ссылка не является вопросом.");
            access.RequireDerive(sourceQuestion);
            var sourceContent = FoundationContent.Parse<QuestionContent>(sourceQuestion.Content);
            foreach (var materialAddress in sourceContent.Materials)
            {
                if (!materials.TryGetValue(materialAddress, out var newMaterialAddress))
                {
                    var sourceMaterial = store.Find(materialAddress) ??
                                         throw FoundationException.Validation("Ссылка на материал недоступна.");
                    if (sourceMaterial.Type != ObjectTypes.Material)
                        throw FoundationException.Validation("Ссылка не является материалом.");
                    access.RequireDerive(sourceMaterial);
                    var materialPolicy = PolicyDocument.Create(sourceMaterial.Policy.Permissions,
                        sourceMaterial.Policy.AuthorDid, new PolicyOrigin("derived", sourceMaterial.Key), now);
                    var inheritedMaterialAuthors = InheritAuthors(sourceMaterial.Authors, sourceMaterial.Key);
                    var materialRole = inheritedMaterialAuthors.IsEmpty || inheritedMaterialAuthors.Any(a => a.Did == did)
                        ? SignatureRoles.Author : SignatureRoles.Coauthor;
                    newMaterialAddress = new Address(Guid.NewGuid(), VersionId.New());
                    var newMaterial = MakeSignedVersion(newMaterialAddress, ObjectTypes.Material, did,
                        sourceMaterial.Content.Clone(), materialPolicy, inheritedMaterialAuthors, null,
                        sourceMaterial.Key, [], did, materialRole, now);
                    versions.Add(newMaterial);
                    materials[materialAddress] = newMaterialAddress;
                }
            }
            var prepared = PrepareQuestion(access, sourceContent, materials);
            var questionPolicy = PolicyDocument.Create(sourceQuestion.Policy.Permissions, sourceQuestion.Policy.AuthorDid,
                new PolicyOrigin("derived", sourceQuestion.Key), now);
            var inheritedAuthors = InheritAuthors(sourceQuestion.Authors, sourceQuestion.Key);
            var role = inheritedAuthors.IsEmpty || inheritedAuthors.Any(a => a.Did == did)
                ? SignatureRoles.Author : SignatureRoles.Coauthor;
            var newQuestionAddress = new Address(Guid.NewGuid(), VersionId.New());
            var newQuestion = MakeSignedVersion(newQuestionAddress, ObjectTypes.Question, did, prepared.Content,
                questionPolicy, inheritedAuthors, null, sourceQuestion.Key, prepared.Links, did, role, now);
            versions.Add(newQuestion);
            questionAddresses.Add(newQuestionAddress);
        }
        return (versions, questionAddresses);
    }

    private StartResearchResult StartFromTemplate(string did, FoundationAccess access, StartResearchInput input,
        DateTimeOffset now)
    {
        if (input.Template is not Address templateAddress)
            throw FoundationException.Validation("Не указана версия шаблона.");
        if (input.Policy?.Permissions != null)
            throw FoundationException.Validation("Политика производного объекта наследуется от исходного.");
        var template = access.Require(templateAddress, ObjectTypes.Template);
        access.RequireDerive(template);
        var templateContent = FoundationContent.Parse<TemplateContent>(template.Content);
        var (versions, questionAddresses) = CloneComposition(access, did, templateContent.Questions, now);
        var researchPolicy = PolicyDocument.Create(template.Policy.Permissions, template.Policy.AuthorDid,
            new PolicyOrigin("derived", template.Key), now);
        var inherited = InheritAuthors(template.Authors, template.Key);
        var role = inherited.IsEmpty || inherited.Any(a => a.Did == did) ? SignatureRoles.Author : SignatureRoles.Coauthor;
        var researchKey = new Address(Guid.NewGuid(), VersionId.New());
        var content = FoundationContent.ToElement(new ResearchContent(input.Title ?? templateContent.Title,
            questionAddresses, input.AdditionalFields));
        ValidateContentOrThrow(ObjectTypes.Research, content);
        var research = MakeSignedVersion(researchKey, ObjectTypes.Research, did, content, researchPolicy, inherited,
            null, template.Key, [.. questionAddresses], did, role, now);
        versions.Add(research);
        store.Append([.. versions]);
        var view = ToView(research, Access(did));
        return new StartResearchResult(view);
    }

    private StartResearchResult StartFromCopy(string did, FoundationAccess access, StartResearchInput input,
        DateTimeOffset now)
    {
        if (input.SourceResearch is not Address sourceAddress)
            throw FoundationException.Validation("Не указана версия исходного исследования.");
        if (input.Policy?.Permissions != null)
            throw FoundationException.Validation("Политика производного объекта наследуется от исходного.");
        var source = access.Require(sourceAddress, ObjectTypes.Research);
        access.RequireDerive(source);
        var sourceContent = FoundationContent.Parse<ResearchContent>(source.Content);
        var (versions, questionAddresses) = CloneComposition(access, did, sourceContent.Questions, now);
        var policy = PolicyDocument.Create(source.Policy.Permissions, source.Policy.AuthorDid,
            new PolicyOrigin("derived", source.Key), now);
        var inherited = InheritAuthors(source.Authors, source.Key);
        var role = inherited.IsEmpty || inherited.Any(a => a.Did == did) ? SignatureRoles.Author : SignatureRoles.Coauthor;
        var researchKey = new Address(Guid.NewGuid(), VersionId.New());
        var content = FoundationContent.ToElement(new ResearchContent(input.Title ?? sourceContent.Title,
            questionAddresses, sourceContent.AdditionalFields));
        ValidateContentOrThrow(ObjectTypes.Research, content);
        var research = MakeSignedVersion(researchKey, ObjectTypes.Research, did, content, policy, inherited, null,
            source.Key, [.. questionAddresses], did, role, now);
        versions.Add(research);
        store.Append([.. versions]);
        return new StartResearchResult(ToView(research, Access(did)));
    }

    /// <summary>Создаёт новую версию исследования с изменённым названием, выбранным вопросом или полями.</summary>
    /// <param name="did">DID сеанса.</param>
    /// <param name="key">Текущая версия исследования.</param>
    /// <param name="input">Изменения.</param>
    /// <param name="ifMatch">ETag текущей версии.</param>
    /// <returns>Новая версия.</returns>
    public ObjectView UpdateResearch(string did, Address key, UpdateResearchInput input, string? ifMatch)
    {
        var access = Access(did);
        var current = access.Require(key, ObjectTypes.Research);
        access.RequireSupplement(current);
        CheckIfMatch(current, ifMatch);
        var old = FoundationContent.Parse<ResearchContent>(current.Content);
        var questions = input.Questions ?? old.Questions;
        if (questions.Count != 1)
            throw FoundationException.Validation("Требуется ровно один вопрос.");
        var oldSet = old.Questions.ToHashSet();
        foreach (var questionAddress in questions)
        {
            var question = store.Find(questionAddress);
            if (question == null || question.Type != ObjectTypes.Question) throw FoundationException.NotFound();
            if (oldSet.Contains(questionAddress)) access.RequireView(question);
            else access.RequireUse(question);
        }
        var additional = input.ClearAdditionalFields ? null : input.AdditionalFields ?? old.AdditionalFields;
        var content = FoundationContent.ToElement(new ResearchContent(input.Title ?? old.Title, questions, additional));
        ValidateContentOrThrow(ObjectTypes.Research, content);
        var version = MakeNextVersion(current, content, [.. questions.Distinct()], did, SignatureRoles.Editor,
            DateTimeOffset.UtcNow);
        store.Append(version);
        return ToView(version, Access(did));
    }
}
