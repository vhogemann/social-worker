namespace SocialWorker.VideoApi.Data.Entities;

public class SharedUserRecord
{
    public Guid Id { get; set; }
    public bool IsActive { get; set; }
    public Guid? PreferredProviderId { get; set; }
}
