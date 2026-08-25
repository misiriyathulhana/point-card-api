
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace ultrapos.Models
{
  
     public class OfferModel
    {
        public string offerID { get; set; }
        public string offerName { get; set; }
        public string offerDesc { get; set; }
        public DateTime StartDate { get; set; }
        public DateTime endDate { get; set; }
        public DateTime createDate { get; set; }
        public string offerStatus { get; set; }
        public string offerLink { get; set; }
        public string offerImage { get; set; }
    }
}

