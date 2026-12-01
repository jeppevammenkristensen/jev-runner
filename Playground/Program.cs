using System.IO.Abstractions;
using AutoSpectre;
using Dumpify;
using FileBasedApp.Toolkit;
using JRK.JevRunner.Annotation;
using JRK.JevRunner.Imaging;
using JRK.JevRunner.Infrastructure;
using JRK.JevRunner.Requests;
using JRK.JevRunner.Responses;
using Playground;
using Meziantou.Framework.Imaging;
using JRK.JevRunner;
using Spectre.Console;
using TruePath;
using static JRK.JevRunner.Annotation.QuestionDefinition;

var connector = new Connector().Prompt();
var jevRunner = connector.GetRunner();

var imagePath = Environment.SpecialFolder.UserProfile.GetSpecialFolder() / "Pictures" / "output3.png";
var imagePath2 = Environment.SpecialFolder.UserProfile.GetSpecialFolder() / "Pictures" / "Test.jpg";

var jevQuery =
    new JevQuery(new FileData("Some.txt", "bla bla bla"), imagePath, imagePath2);
        

var response = await jevQuery.Execute(jevRunner);

foreach (var responseAnswer in response.Response.Answers)
{
    AnsiConsole.MarkupLineInterpolated($"[bold]{responseAnswer.Name}[/]");

    responseAnswer.Answer.Value.Dump();
}

var boxAnswers = response.Response.Answers.Select(x => x.Answer).OnlyBoxAnswer().Where(x => x.Confidence.Value >= 0.28);

var rendered = new BoxRenderer()
    .DrawBox(imagePath2, boxAnswers, Colors.Green);

var outputPng = imagePath2 / ".." / (imagePath2.GetFilenameWithoutExtension() + "_mod" + imagePath.GetExtensionWithDot());
await outputPng.WriteAllBytesAsync(rendered, CancellationToken.None);

return;

public class FileData : AssetState
{
    public string File { get; set; }
    public string FileText { get; set; }

    public FileData(string file, string fileText)
    {
        File = file;
        FileText = fileText;
    }
}

/// <summary>Provides instructions and ordered choices for classifying file content.</summary>
public class ChoiceQuestionDefinition : IChoiceQuestionDefinition<string>
{
    public ChoiceQuestionDefinition(string instructions, params ChoiceCriteria[] choices)
    {
        Instructions = instructions;
        Choices = choices;
    }

    public string Instructions { get; }
    public ChoiceCriteria[] Choices { get; }
}

/// <summary>Provides instructions and criteria for scoring the supplied file's information quality.</summary>
public class ScoreQuestionDefinition : IScoreQuestionDefinition<FormattableString>
{
    public ScoreQuestionDefinition(FormattableString instructions, params string[] criterias)
    {
        Instructions = instructions;
        Criterias = criterias;
    }

    public FormattableString Instructions { get; }
    public string[] Criterias { get; }
}



public class CustomInstruction : InstructionWithState<FileData>
{
    public CustomInstruction(string name)
    {
        Name = name;
        Question = FormatInstruction($"{GetInstructionPath(() => Name)} matches {GetStatePath(x => x.File)}");
    }

    public string Name { get; }
    public string Question { get; private set; }
}

//[JevQuery]
public partial class JevQuery : IJevQueryProcessRequestBeforeExecution
{
    public AssetAndStateReference Photo { get; }
    
    public JevQuery(FileData state, AbsolutePath photo, AbsolutePath photo2)
    {  
        Photo = photo.CreateAssetWithAdjustments("Photo", null);
        Photo2 = photo2.CreateAssetWithAdjustments("Photo2", null);
        State = state;

        HasBeard = NoulInterpolated($"{Photo2} has a person in it");
        // FindPerson = new GenericBoxQuestionDefinition<FormattableString>($"Find the head in the {Photo} ");
        // FindMustache = new GenericBoxQuestionDefinition<FormattableString>($"Find the mustache in the {Photo}");

        CustomInstruction = Noul(new CustomInstruction("Some"));

        ChoiceQuestionDefinition = ChoiceInterpolated(
            $"Classify the {State.GetPath(x => x.FileText)} in the supplied file.",
            new ChoiceCriteria("Placeholder", "The text is filler or placeholder content, such as 'bla bla bla'."),
            new ChoiceCriteria("Meaningful",
                "The text conveys meaningful information rather than placeholder content."));
        
        ScoreQuestionDefinition = new ScoreQuestionDefinition(
            $"Score the information quality of {State.GetPath(x => x.FileText)}.",
            "The text conveys meaningful information rather than filler or placeholder content.",
            "The text is clear and understandable.",
            "The text provides specific, useful details.");

        FindPerson = BoxInterpolated($"The visible face of a person in {Photo2} with hair, ears beard");
        TextOnTShirt = BoxInterpolated($"Find a word or sentence of text on a tshirt {Photo2}");
    }

    public GenericBoxQuestionDefinition<FormattableString> TextOnTShirt { get; set; }

    public AssetAndStateReference Photo2 { get; set; }

    // public GenericBoxQuestionDefinition<FormattableString> FindMustache { get; set; }
    //
     public GenericBoxQuestionDefinition<FormattableString> FindPerson { get; private set; }

    private FileData State { get; }
    public GenericNoulQuestionDefinition<FormattableString> HasBeard { get; }
    public GenericChoiceQuestionDefinition<FormattableString> ChoiceQuestionDefinition { get; }
    public ScoreQuestionDefinition ScoreQuestionDefinition { get; }
    public GenericNoulQuestionDefinition<CustomInstruction> CustomInstruction { get; set; }

    public Request ProcessRequestBeforeExecution(Request request)
    {
        return request.EnableLongContext();
    }
}
