// Fakültenin değişmez not kuralı sürümünü (harf eşikleri, sınav ağırlıkları, bütünleme politikası) tanımlar.
namespace SDS.Domain.Entities;

public sealed class GradingPolicyVersion
{
    public Guid Id { get; set; }
    public Guid FacultyId { get; set; }
    public int VersionNo { get; set; }
    public Guid EffectiveTermId { get; set; }
    public decimal AaMinimum { get; set; }
    public decimal BaMinimum { get; set; }
    public decimal BbMinimum { get; set; }
    public decimal CbMinimum { get; set; }
    public decimal CcMinimum { get; set; }
    public decimal DcMinimum { get; set; }
    public decimal MidtermWeight { get; set; }
    public decimal FinalWeight { get; set; }
    public decimal MakeUpWeight { get; set; }
    public decimal OutcomeSuccessThreshold { get; set; } = 60m;
    public MakeUpPolicy MakeUpPolicy { get; set; } = MakeUpPolicy.ReplacesFinal;
    public string Reason { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public Guid? CreatedByUserId { get; set; }
    public Faculty Faculty { get; set; } = null!;
    public Term EffectiveTerm { get; set; } = null!;
}

public enum MakeUpPolicy
{
    ReplacesFinal,
    OnlyIfHigher
}
