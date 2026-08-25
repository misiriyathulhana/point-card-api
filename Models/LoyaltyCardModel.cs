namespace ultrapos.Models
{
    public class LoyaltyCardModel
    {
        public string CardID { get; set; }
        public string CardType { get; set; }
        public string CardDescription { get; set; }
        public decimal PCAmount { get; set; }
        public decimal PCPoints { get; set; }
        public decimal PRPoints { get; set; }
        public decimal PRAmount { get; set; }
        public decimal PointValue { get; set; }
    }
}
