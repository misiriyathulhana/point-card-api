using System;

namespace ultrapos.Models
{
    public class MemberModel
    {
        public string RegNo { get; set; }
        public DateTime RegDate { get; set; }
        public string MemberName { get; set; }
        public DateTime? Dob { get; set; }
        public string Nationality { get; set; }
        public string Sex { get; set; }
        public string ResPhone { get; set; }
        public string MobileNo1 { get; set; }
        public string MobileNo2 { get; set; }
        public string PostBox { get; set; }
        public string Email { get; set; }

        public string Country { get; set; }
        public string City { get; set; }
        public string Address { get; set; }

        public string District { get; set; }

        public string Status { get; set; }
        public string CardID { get; set; }// ✅ linked to loyalty_card_master

        public string Password { get; set; }
        public string ConfirmPassword { get; set; }
       
    }
}
