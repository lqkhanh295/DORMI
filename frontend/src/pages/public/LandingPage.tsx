import { useState } from 'react';
import { HeroSearch } from '../../components/landing/HeroSearch';
import { FeaturedRooms } from '../../components/landing/FeaturedRooms';
import { ProblemSolutionSection } from '../../components/landing/ProblemSolutionSection';
import { KeyFeaturesSection } from '../../components/landing/KeyFeaturesSection';
import { VerificationSection } from '../../components/landing/VerificationSection';
import { RoommateMatcherPreview } from '../../components/landing/RoommateMatcherPreview';
import WebReviewsSection from '../../components/landing/WebReviewsSection';
import { TeamSection } from '../../components/landing/TeamSection';
import { FinalCTA } from '../../components/landing/FinalCTA';

export default function LandingPage() {
  const [district, setDistrict] = useState('');
  const [price, setPrice] = useState('');
  const [query, setQuery] = useState('');
  const [roomType, setRoomType] = useState('');
  const [verifiedOnly, setVerifiedOnly] = useState(false);

  const handleResetFilters = () => {
    setDistrict('');
    setPrice('');
    setQuery('');
    setRoomType('');
    setVerifiedOnly(false);
  };

  return (
    <div className="space-y-0">
      {/* 1. CALL TO ACTION BANNER (TOP OF PAGE) */}
      <FinalCTA />

      {/* 1. COMPACT HERO & INSTANT SEARCH BAR (AIRBNB STYLE) */}
      <HeroSearch 
        district={district}
        onDistrictChange={setDistrict}
        price={price}
        onPriceChange={setPrice}
        query={query}
        onQueryChange={setQuery}
        roomType={roomType}
        onRoomTypeChange={setRoomType}
        verifiedOnly={verifiedOnly}
        onVerifiedOnlyChange={setVerifiedOnly}
        onResetFilters={handleResetFilters}
      />

      {/* 2. LIVE AVAILABLE ROOMS GRID (FIRST SCREEN DIRECT VIEW) */}
      <FeaturedRooms 
        district={district}
        price={price}
        query={query}
        roomType={roomType}
        verifiedOnly={verifiedOnly}
        onResetFilters={handleResetFilters}
      />

      {/* 3. VẤN ĐỀ VÀ GIẢI PHÁP (PROBLEM & SOLUTION) */}
      <ProblemSolutionSection />

      {/* 4. TÍNH NĂNG CHÍNH (KEY FEATURES) */}
      <KeyFeaturesSection />

      {/* 5. QUY TRÌNH XÁC MINH 3 LỚP (VERIFICATION & TRUST) */}
      <VerificationSection />

      {/* 6. ROOMMATE MATCHER (GHÉP BẠN Ở GHÉP) */}
      <RoommateMatcherPreview />

      {/* 7. ĐÁNH GIÁ WEBSITE TỪ KHÁCH HÀNG */}
      <WebReviewsSection />

      {/* 8. ĐỘI NGŨ PHÁT TRIỂN DỰ ÁN (TEAM MEMBERS - CÁCH 1) */}
      <TeamSection />

    </div>
  );
}
