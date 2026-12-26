namespace SocialWorker.VideoApi.Data.Entities;

public enum VideoAspectRatio
{
    Landscape16x9 = 0,
    Portrait9x16 = 1,
    Auto = 2
}

public enum VideoFramingMode
{
    Crop = 0,
    BlurPad = 1
}

public enum VideoProjectStatus
{
    Uploading = 0,
    Ingesting = 1,
    Transcribed = 2,
    Editing = 3,
    ReadyForReview = 4,
    Rendering = 5,
    Rendered = 6,
    Failed = 7
}

public enum VideoUploadStatus
{
    Active = 0,
    Assembling = 1,
    Completed = 2,
    Expired = 3,
    Failed = 4
}

public enum VideoEdlRevisionAuthor
{
    Baseline = 0,
    User = 1,
    Agent = 2
}

public enum VideoVisualAssetKind
{
    Chart = 0,
    Diagram = 1,
    GeneratedImage = 2,
    UploadedImage = 3,
    TemplateCard = 4,
    CodeBlock = 5,
    LinkCard = 6,
    MotionGraphic = 7
}

public enum VideoSourceClipStatus
{
    Uploading = 0,
    Ingesting = 1,
    Ready = 2,
    Failed = 3
}

public enum VideoVersionKind
{
    Main = 0,
    Short = 1,
    Cutdown = 2,
    Custom = 3
}

public enum VideoVersionStatus
{
    Draft = 0,
    Editing = 1,
    ReadyForReview = 2,
    Rendering = 3,
    Rendered = 4,
    Failed = 5
}
